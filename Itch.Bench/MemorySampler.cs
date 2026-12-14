using System.Diagnostics;

namespace Itch.Bench;

public readonly record struct MemorySample(double ElapsedMilliseconds, long ManagedHeapBytes, long WorkingSetBytes);

public sealed class MemorySampler : IDisposable
{
    public const int DefaultCapacity = 65_536;

    private readonly MemorySample[] _samples;
    private readonly ManualResetEventSlim _stopSignal = new();
    private readonly Thread _thread;
    private long _startTimestamp;
    private TimeSpan _interval;
    private int _count;
    private bool _started;
    private bool _stopped;

    public MemorySampler(TimeSpan interval, int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 2);

        _interval = interval;
        _samples = new MemorySample[capacity];
        _thread = new Thread(Run) { IsBackground = true, Name = "bench-memory-sampler" };
    }

    public long PeakManagedHeapBytes { get; private set; }

    public long PeakWorkingSetBytes { get; private set; }

    public TimeSpan CurrentInterval => _interval;

    public ReadOnlySpan<MemorySample> Samples =>
        _stopped ? _samples.AsSpan(0, _count) : throw new InvalidOperationException("Stop the sampler first.");

    public void Start()
    {
        if (_started)
        {
            throw new InvalidOperationException("Sampler already started.");
        }

        _started = true;
        _startTimestamp = Stopwatch.GetTimestamp();
        _thread.Start();
    }

    public void Stop()
    {
        if (!_started || _stopped)
        {
            return;
        }

        _stopSignal.Set();
        _thread.Join();
        TakeSample();
        _stopped = true;
    }

    public void Dispose()
    {
        Stop();
        _stopSignal.Dispose();
    }

    private void Run()
    {
        TakeSample();
        while (!_stopSignal.Wait(_interval))
        {
            TakeSample();
        }
    }

    private void TakeSample()
    {
        var sample = new MemorySample(
            Stopwatch.GetElapsedTime(_startTimestamp).TotalMilliseconds,
            GC.GetTotalMemory(forceFullCollection: false),
            Environment.WorkingSet);

        PeakManagedHeapBytes = Math.Max(PeakManagedHeapBytes, sample.ManagedHeapBytes);
        PeakWorkingSetBytes = Math.Max(PeakWorkingSetBytes, sample.WorkingSetBytes);

        if (_count == _samples.Length)
        {
            for (var index = 0; index < _count / 2; index++)
            {
                _samples[index] = _samples[index * 2];
            }

            _count /= 2;
            _interval *= 2;
        }

        _samples[_count++] = sample;
    }
}
