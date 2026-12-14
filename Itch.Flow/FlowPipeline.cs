using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;
using Itch.Core;

namespace Itch.Flow;

public sealed record FlowCounts(
    long Messages,
    long BytesRead,
    long Bars,
    long ReaderWaits,
    IReadOnlyList<long> MessagesPerLane,
    int RawBatchesCreated,
    int ParsedBatchesCreated,
    long PooledBatchBytes);

public sealed class FlowPipeline : IDisposable
{
    private readonly FlowOptions _options;
    private readonly ulong _windowNanoseconds;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly StagePool<RawBatch> _rawPool;
    private readonly StagePool<ParsedBatch> _parsedPool;
    private readonly Channel<RawBatch>[] _rawQueues;
    private readonly Channel<ParsedBatch>[] _parsedQueues;
    private readonly Channel<List<OhlcBar>> _barsQueue;
    private readonly long[] _messagesPerLane;
    private long _messages;
    private long _bytesRead;
    private long _readerWaits;
    private long _bars;

    private FlowPipeline(ulong windowNanoseconds, FlowOptions options)
    {
        _options = options;
        _windowNanoseconds = windowNanoseconds;
        _rawPool = new StagePool<RawBatch>(() => new RawBatch(options.RawBatchBytes));
        _parsedPool = new StagePool<ParsedBatch>(() => new ParsedBatch(options.BatchSize));
        _rawQueues = CreateQueues<RawBatch>(options);
        _parsedQueues = CreateQueues<ParsedBatch>(options);
        _barsQueue = Channel.CreateBounded<List<OhlcBar>>(new BoundedChannelOptions(options.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
        _messagesPerLane = new long[options.Lanes];
    }

    public static async Task<FlowCounts> RunAsync(
        Stream input,
        TextWriter output,
        ulong windowNanoseconds,
        FlowOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        using var pipeline = new FlowPipeline(windowNanoseconds, options);
        return await pipeline.ExecuteAsync(input, output);
    }

    public void Dispose() => _cancellation.Dispose();

    private static Channel<T>[] CreateQueues<T>(FlowOptions options)
    {
        var queues = new Channel<T>[options.Lanes];
        for (var lane = 0; lane < queues.Length; lane++)
        {
            queues[lane] = Channel.CreateBounded<T>(new BoundedChannelOptions(options.QueueCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = true
            });
        }

        return queues;
    }

    private async Task<FlowCounts> ExecuteAsync(Stream input, TextWriter output)
    {
        var token = _cancellation.Token;

        var read = Task.Factory.StartNew(
            () => Guard(() => ReadStage(input, token)),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        var parse = Enumerable.Range(0, _options.Lanes)
            .Select(lane => Task.Run(() => GuardAsync(() => ParseStage(lane, token))))
            .ToArray();
        var process = Enumerable.Range(0, _options.Lanes)
            .Select(lane => Task.Run(() => GuardAsync(() => ProcessStage(lane, token))))
            .ToArray();
        var completeBars = CompleteBarsQueueAfter(process);
        var write = Task.Run(() => GuardAsync(() => WriteStage(output, token)));

        Task[] stages = [read, .. parse, .. process, completeBars, write];
        try
        {
            await Task.WhenAll(stages);
        }
        catch
        {
            ThrowFirstFailure(stages);
            throw;
        }

        var rawCreated = _rawPool.Created;
        var parsedCreated = _parsedPool.Created;
        return new FlowCounts(
            _messages,
            _bytesRead,
            _bars,
            _readerWaits,
            _messagesPerLane,
            rawCreated,
            parsedCreated,
            (long)rawCreated * _options.RawBatchBytes
                + (long)parsedCreated * _options.BatchSize * Unsafe.SizeOf<ItchMessage>());
    }

    private void ReadStage(Stream input, CancellationToken token)
    {
        var reader = new ItchFrameReader(input);
        var current = new RawBatch?[_options.Lanes];

        while (reader.TryRead(out var message))
        {
            var lane = BinaryPrimitives.ReadUInt16BigEndian(message.Slice(1, 2)) % _options.Lanes;
            var batch = current[lane] ??= _rawPool.Rent();
            if (!batch.TryAppend(message))
            {
                Send(lane, batch, token);
                batch = current[lane] = _rawPool.Rent();
                if (!batch.TryAppend(message))
                {
                    throw new InvalidOperationException("An empty raw batch cannot hold a single message.");
                }
            }

            if (batch.Count == _options.BatchSize)
            {
                Send(lane, batch, token);
                current[lane] = null;
            }
        }

        for (var lane = 0; lane < current.Length; lane++)
        {
            if (current[lane] is { Count: > 0 } batch)
            {
                Send(lane, batch, token);
            }
            else if (current[lane] is { } empty)
            {
                _rawPool.Return(empty);
            }
        }

        foreach (var queue in _rawQueues)
        {
            queue.Writer.Complete();
        }

        _messages = reader.MessagesRead;
        _bytesRead = reader.BytesRead;
    }

    private void Send(int lane, RawBatch batch, CancellationToken token)
    {
        var writer = _rawQueues[lane].Writer;
        while (!writer.TryWrite(batch))
        {
            _readerWaits++;
            if (!writer.WaitToWriteAsync(token).AsTask().GetAwaiter().GetResult())
            {
                throw new InvalidOperationException($"Parse queue for lane {lane} closed unexpectedly.");
            }
        }
    }

    private async Task ParseStage(int lane, CancellationToken token)
    {
        var output = _parsedQueues[lane].Writer;
        long messages = 0;

        await foreach (var raw in _rawQueues[lane].Reader.ReadAllAsync(token))
        {
            var parsed = _parsedPool.Rent();
            Parse(raw, parsed);
            messages += parsed.Count;
            raw.Reset();
            _rawPool.Return(raw);
            await output.WriteAsync(parsed, token);
        }

        output.Complete();
        _messagesPerLane[lane] = messages;
    }

    private static void Parse(RawBatch raw, ParsedBatch parsed)
    {
        ReadOnlySpan<byte> frames = raw.Buffer.AsSpan(0, raw.Length);
        while (!frames.IsEmpty)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(frames);
            parsed.Add(ItchParser.Parse(frames.Slice(2, length)));
            frames = frames[(2 + length)..];
        }
    }

    private async Task ProcessStage(int lane, CancellationToken token)
    {
        var processor = new ItchProcessor(_windowNanoseconds);
        var output = _barsQueue.Writer;

        await foreach (var parsed in _parsedQueues[lane].Reader.ReadAllAsync(token))
        {
            var bars = Process(processor, parsed);
            parsed.Reset();
            _parsedPool.Return(parsed);
            if (bars is not null)
            {
                await output.WriteAsync(bars, token);
            }
        }

        var remaining = processor.Flush();
        if (remaining.Count > 0)
        {
            await output.WriteAsync(new List<OhlcBar>(remaining), token);
        }
    }

    private static List<OhlcBar>? Process(ItchProcessor processor, ParsedBatch batch)
    {
        List<OhlcBar>? bars = null;
        foreach (ref readonly var message in batch.AsSpan())
        {
            var closed = processor.Process(message);
            if (closed.Count > 0)
            {
                (bars ??= []).AddRange(closed);
            }
        }

        return bars;
    }

    private async Task CompleteBarsQueueAfter(Task[] process)
    {
        try
        {
            await Task.WhenAll(process);
        }
        finally
        {
            _barsQueue.Writer.TryComplete();
        }
    }

    private async Task WriteStage(TextWriter output, CancellationToken token)
    {
        long bars = 0;
        output.WriteLine(OhlcCsv.Header);

        await foreach (var batch in _barsQueue.Reader.ReadAllAsync(token))
        {
            foreach (var bar in batch)
            {
                OhlcCsv.Write(output, bar);
            }

            bars += batch.Count;
        }

        output.Flush();
        _bars = bars;
    }

    private void Guard(Action stage)
    {
        try
        {
            stage();
        }
        catch
        {
            _cancellation.Cancel();
            throw;
        }
    }

    private async Task GuardAsync(Func<Task> stage)
    {
        try
        {
            await stage();
        }
        catch
        {
            _cancellation.Cancel();
            throw;
        }
    }

    private static void ThrowFirstFailure(Task[] stages)
    {
        foreach (var stage in stages)
        {
            if (stage.Exception?.InnerException is { } failure and not OperationCanceledException)
            {
                ExceptionDispatchInfo.Throw(failure);
            }
        }
    }
}
