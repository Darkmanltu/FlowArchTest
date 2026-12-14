using System.Diagnostics;
using System.Globalization;
using Itch.DataGen;

const string usage =
    "Usage: Itch.DataGen <output-file> <message-count> [--stocks N] [--seed N] [--skew X] [--live-orders N]";

if (args.Length < 2 || args.Length % 2 != 0 ||
    !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var messageCount))
{
    Console.Error.WriteLine(usage);
    return 2;
}

var options = new GeneratorOptions(messageCount);
for (var index = 2; index < args.Length; index += 2)
{
    var value = args[index + 1];
    var parsed = args[index] switch
    {
        "--stocks" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var stocks) =>
            options with { Stocks = stocks },
        "--seed" when int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seed) =>
            options with { Seed = seed },
        "--skew" when double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var skew) =>
            options with { Skew = skew },
        "--live-orders" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var live) =>
            options with { LiveOrders = live },
        _ => null
    };

    if (parsed is null)
    {
        Console.Error.WriteLine($"Invalid option '{args[index]} {value}'.");
        Console.Error.WriteLine(usage);
        return 2;
    }

    options = parsed;
}

try
{
    ItchGenerator.Validate(options);
}
catch (ArgumentOutOfRangeException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

var stopwatch = Stopwatch.StartNew();
GeneratorStats stats;
using (var output = new FileStream(args[0], FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
{
    stats = ItchGenerator.Generate(output, options);
}

stopwatch.Stop();
var fileBytes = new FileInfo(args[0]).Length;
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"""
    Wrote {stats.Messages:N0} messages ({fileBytes / 1_048_576.0:N1} MiB) to {args[0]} in {stopwatch.Elapsed.TotalSeconds:N2} s
    Stocks {options.Stocks}, seed {options.Seed}, skew {options.Skew}, live-order target {options.LiveOrders:N0}
    Trades {stats.Trades:N0}, volume {stats.Volume:N0}
    Live orders: peak {stats.PeakLiveOrders:N0}, at end {stats.FinalLiveOrders:N0}
    """));
return 0;
