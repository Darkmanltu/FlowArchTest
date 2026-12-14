using Itch.DataGen;
using Itch.Flow;
using Itch.Monolith;
using Xunit;

namespace Itch.Tests;

public sealed class FlowPipelineTests
{
    private const ulong Minute = 60_000_000_000;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly byte[] Day = GenerateDay(new GeneratorOptions(60_000, Stocks: 40, LiveOrders: 2_000));

    [Theory]
    [InlineData(1, 64, 1024)]
    [InlineData(2, 64, 1024)]
    [InlineData(4, 64, 1024)]
    [InlineData(7, 16, 100)]
    [InlineData(3, 1, 1)]
    public async Task ProducesSameBarsAsMonolith(int lanes, int capacity, int batchSize)
    {
        var monolith = new StringWriter();
        var monolithCounts = MonolithRunner.Run(new MemoryStream(Day), monolith, Minute);

        var flow = new StringWriter();
        var flowCounts = await FlowPipeline
            .RunAsync(new MemoryStream(Day), flow, Minute, new FlowOptions(lanes, capacity, batchSize))
            .WaitAsync(Timeout);

        var monolithLines = Lines(monolith);
        var flowLines = Lines(flow);
        Assert.Equal(monolithLines[0], flowLines[0]);
        Assert.Equal(monolithLines.Skip(1).Order(StringComparer.Ordinal), flowLines.Skip(1).Order(StringComparer.Ordinal));
        Assert.Equal(monolithCounts.Messages, flowCounts.Messages);
        Assert.Equal(monolithCounts.BytesRead, flowCounts.BytesRead);
        Assert.Equal(monolithCounts.Bars, flowCounts.Bars);
        Assert.Equal(flowCounts.Messages, flowCounts.MessagesPerLane.Sum());
    }

    [Fact]
    public async Task PoolsStayWithinQueueBound()
    {
        var options = new FlowOptions(Lanes: 3, QueueCapacity: 2, BatchSize: 16);

        var counts = await FlowPipeline
            .RunAsync(new MemoryStream(Day), TextWriter.Null, Minute, options)
            .WaitAsync(Timeout);

        var bound = options.Lanes * (options.QueueCapacity + 3);
        Assert.InRange(counts.RawBatchesCreated, 1, bound);
        Assert.InRange(counts.ParsedBatchesCreated, 1, bound);
    }

    [Fact]
    public async Task KeepsEachStockInOneLane()
    {
        var singleStock = GenerateDay(new GeneratorOptions(5_000, Stocks: 1, LiveOrders: 100));

        var counts = await FlowPipeline
            .RunAsync(new MemoryStream(singleStock), TextWriter.Null, Minute, new FlowOptions(Lanes: 4))
            .WaitAsync(Timeout);

        Assert.Equal(4, counts.MessagesPerLane[0]);
        Assert.Equal(counts.Messages - 4, counts.MessagesPerLane[1]);
        Assert.Equal(0, counts.MessagesPerLane[2]);
        Assert.Equal(0, counts.MessagesPerLane[3]);
    }

    [Fact]
    public async Task ParseFailureStopsPipelineWithOriginalException()
    {
        byte[] badFrame = [0x00, 0x05, (byte)'A', 0x00, 0x01, 0x00, 0x00];
        var input = new MemoryStream([.. Day.AsSpan(0, Day.Length / 2), .. badFrame, .. Day.AsSpan(Day.Length / 2)]);

        await Assert.ThrowsAsync<InvalidDataException>(() => FlowPipeline
            .RunAsync(input, TextWriter.Null, Minute, new FlowOptions(Lanes: 2, QueueCapacity: 1, BatchSize: 8))
            .WaitAsync(Timeout));
    }

    [Fact]
    public async Task TruncatedInputStopsPipelineWithOriginalException()
    {
        var input = new MemoryStream(Day, 0, Day.Length - 1);

        await Assert.ThrowsAsync<EndOfStreamException>(() => FlowPipeline
            .RunAsync(input, TextWriter.Null, Minute, new FlowOptions(Lanes: 2, QueueCapacity: 1, BatchSize: 8))
            .WaitAsync(Timeout));
    }

    [Fact]
    public async Task EmptyInputWritesOnlyHeader()
    {
        var output = new StringWriter();

        var counts = await FlowPipeline
            .RunAsync(new MemoryStream(), output, Minute, new FlowOptions())
            .WaitAsync(Timeout);

        Assert.Equal(0, counts.Messages);
        Assert.Equal(0, counts.Bars);
        Assert.Single(Lines(output));
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 1, 0)]
    public async Task RejectsInvalidOptions(int lanes, int capacity, int batchSize)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FlowPipeline.RunAsync(
            new MemoryStream(), TextWriter.Null, Minute, new FlowOptions(lanes, capacity, batchSize)));
    }

    private static string[] Lines(StringWriter writer) =>
        writer.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static byte[] GenerateDay(GeneratorOptions options)
    {
        var output = new MemoryStream();
        ItchGenerator.Generate(output, options);
        return output.ToArray();
    }
}
