using Itch.Core;
using Itch.DataGen;
using Itch.Monolith;
using Xunit;

namespace Itch.Tests;

public sealed class MonolithRunnerTests
{
    private const ulong Minute = 60_000_000_000;

    [Fact]
    public void FormatsBarAsInvariantCsvLine()
    {
        var output = new StringWriter();

        OhlcCsv.Write(output, new OhlcBar(65_535, 57_540_000_000_000, 1, 2_000_000_000, 3, 4, ulong.MaxValue, 6));

        Assert.Equal(
            "65535,57540000000000,1,2000000000,3,4,18446744073709551615,6" + Environment.NewLine,
            output.ToString());
    }

    [Fact]
    public void EmptyInputWritesOnlyHeader()
    {
        var output = new StringWriter();

        var counts = MonolithRunner.Run(new MemoryStream(), output, Minute);

        Assert.Equal(new RunCounts(0, 0, 0), counts);
        Assert.Equal(OhlcCsv.Header + Environment.NewLine, output.ToString());
    }

    [Fact]
    public void StreamsSameBarsAsDirectProcessing()
    {
        var input = new MemoryStream();
        var stats = ItchGenerator.Generate(input, new GeneratorOptions(50_000, Stocks: 50, LiveOrders: 2_000));
        var bytes = input.ToArray();

        var output = new StringWriter();
        var counts = MonolithRunner.Run(new MemoryStream(bytes), output, Minute);

        var expected = new StringWriter();
        expected.WriteLine(OhlcCsv.Header);
        var processor = new ItchProcessor(Minute);
        var reader = new ItchFrameReader(new MemoryStream(bytes));
        while (reader.TryRead(out var payload))
        {
            foreach (var bar in processor.Process(ItchParser.Parse(payload)))
            {
                OhlcCsv.Write(expected, bar);
            }
        }

        foreach (var bar in processor.Flush())
        {
            OhlcCsv.Write(expected, bar);
        }

        Assert.Equal(expected.ToString(), output.ToString());
        Assert.Equal(stats.Messages, counts.Messages);
        Assert.Equal(bytes.Length, counts.BytesRead);
        Assert.Equal(output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length - 1, counts.Bars);
    }
}
