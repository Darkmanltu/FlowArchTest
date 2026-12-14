using System.Security.Cryptography;
using Itch.Core;
using Itch.DataGen;
using Xunit;

namespace Itch.Tests;

public sealed class ItchGeneratorTests
{
    private static readonly GeneratorOptions SmallDay = new(50_000, Stocks: 50, LiveOrders: 2_000);

    [Fact]
    public void SameSeedProducesIdenticalBytes()
    {
        var first = Generate(SmallDay, out _);
        var second = Generate(SmallDay, out _);
        var otherSeed = Generate(SmallDay with { Seed = 7 }, out _);

        Assert.Equal(SHA256.HashData(first), SHA256.HashData(second));
        Assert.NotEqual(SHA256.HashData(first), SHA256.HashData(otherSeed));
    }

    [Fact]
    public void WritesExactlyRequestedMessageCount()
    {
        var bytes = Generate(SmallDay, out var stats);
        var reader = new ItchFrameReader(new MemoryStream(bytes));
        while (reader.TryRead(out _))
        {
        }

        Assert.Equal(SmallDay.MessageCount, stats.Messages);
        Assert.Equal(SmallDay.MessageCount, reader.MessagesRead);
    }

    [Fact]
    public void CoreProcessesGeneratedDayAndTotalsMatch()
    {
        var bytes = Generate(SmallDay, out var stats);
        var reader = new ItchFrameReader(new MemoryStream(bytes));
        var processor = new ItchProcessor(60_000_000_000);
        var bars = new List<OhlcBar>();
        var types = new HashSet<byte>();
        ulong previousTimestamp = 0;

        while (reader.TryRead(out var payload))
        {
            var message = ItchParser.Parse(payload);
            Assert.True(message.TimestampNanoseconds >= previousTimestamp);
            previousTimestamp = message.TimestampNanoseconds;
            types.Add(message.Type);
            bars.AddRange(processor.Process(message));
        }

        bars.AddRange(processor.Flush());

        Assert.Equal(stats.Trades, bars.Sum(bar => (long)bar.TradeCount));
        Assert.Equal(stats.Volume, bars.Aggregate(0UL, (total, bar) => total + bar.Volume));
        Assert.Equal(stats.FinalLiveOrders, processor.TrackedOrderCount);
        Assert.Superset("SRAFEXCDUPQ"u8.ToArray().ToHashSet(), types);
    }

    [Fact]
    public void LiveOrdersStayNearTarget()
    {
        Generate(new GeneratorOptions(300_000, Stocks: 100, LiveOrders: 5_000), out var stats);

        Assert.InRange(stats.FinalLiveOrders, 2_500, 10_000);
        Assert.InRange(stats.PeakLiveOrders, 5_000, 10_000);
    }

    [Fact]
    public void RejectsMessageCountBelowFixedMessages()
    {
        var options = new GeneratorOptions(100, Stocks: 50);

        Assert.Throws<ArgumentOutOfRangeException>(() => ItchGenerator.Validate(options));
    }

    [Fact]
    public void ZipfSkewConcentratesOnTopRanks()
    {
        var random = new Random(1);
        var uniform = Histogram(new ZipfSampler(10, 0), random);
        var skewed = Histogram(new ZipfSampler(10, 2), random);

        Assert.All(uniform, count => Assert.InRange(count, 9_000, 11_000));
        Assert.True(skewed[0] > 50_000);
        Assert.True(skewed[0] > skewed[1] && skewed[1] > skewed[9]);
    }

    private static int[] Histogram(ZipfSampler sampler, Random random)
    {
        var counts = new int[10];
        for (var index = 0; index < 100_000; index++)
        {
            counts[sampler.Next(random)]++;
        }

        return counts;
    }

    private static byte[] Generate(GeneratorOptions options, out GeneratorStats stats)
    {
        var output = new MemoryStream();
        stats = ItchGenerator.Generate(output, options);
        return output.ToArray();
    }
}
