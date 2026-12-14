using Itch.Core;

namespace Itch.Monolith;

public readonly record struct RunCounts(long Messages, long BytesRead, long Bars);

public static class MonolithRunner
{
    public static RunCounts Run(Stream input, TextWriter output, ulong windowNanoseconds)
    {
        var reader = new ItchFrameReader(input);
        var processor = new ItchProcessor(windowNanoseconds);
        long bars = 0;

        output.WriteLine(OhlcCsv.Header);
        while (reader.TryRead(out var payload))
        {
            bars += Write(output, processor.Process(ItchParser.Parse(payload)));
        }

        bars += Write(output, processor.Flush());
        output.Flush();
        return new RunCounts(reader.MessagesRead, reader.BytesRead, bars);
    }

    private static int Write(TextWriter output, IReadOnlyList<OhlcBar> bars)
    {
        for (var index = 0; index < bars.Count; index++)
        {
            OhlcCsv.Write(output, bars[index]);
        }

        return bars.Count;
    }
}
