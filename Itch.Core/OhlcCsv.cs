using System.Globalization;

namespace Itch.Core;

public static class OhlcCsv
{
    public const string Header = "stock_locate,window_start_ns,open,high,low,close,volume,trade_count";

    private const int MaximumLineLength = 128;

    public static void Write(TextWriter writer, in OhlcBar bar)
    {
        Span<char> line = stackalloc char[MaximumLineLength];
        var length = 0;
        Append(line, ref length, bar.StockLocate);
        Append(line, ref length, bar.WindowStartNanoseconds);
        Append(line, ref length, bar.Open);
        Append(line, ref length, bar.High);
        Append(line, ref length, bar.Low);
        Append(line, ref length, bar.Close);
        Append(line, ref length, bar.Volume);
        Append(line, ref length, bar.TradeCount);
        writer.WriteLine(line[..length]);
    }

    private static void Append<T>(Span<char> line, ref int length, T value)
        where T : ISpanFormattable
    {
        if (length > 0)
        {
            line[length++] = ',';
        }

        if (!value.TryFormat(line[length..], out var written, default, CultureInfo.InvariantCulture))
        {
            throw new InvalidOperationException("OHLC CSV line exceeds its buffer.");
        }

        length += written;
    }
}
