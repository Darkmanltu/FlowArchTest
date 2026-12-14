using System.Globalization;
using System.Text;
using Itch.Bench;
using Itch.Flow;

const string usage =
    "Usage: Itch.Flow <itch-file> <output.csv> <window-seconds> [--lanes N] [--capacity N] [--batch N] " +
    "[--results path] [--timeline path]";

if (args.Length < 3 || (args.Length - 3) % 2 != 0 ||
    !ulong.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var windowSeconds) ||
    windowSeconds == 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

var inputPath = args[0];
var outputPath = args[1];
var options = new FlowOptions();
string? resultsPath = Path.Combine("output", "results.csv");
string? timelinePath = null;
for (var index = 3; index < args.Length; index += 2)
{
    var value = args[index + 1];
    var valid = true;
    switch (args[index])
    {
        case "--lanes":
            valid = TryParseCount(value, out var lanes);
            options = options with { Lanes = lanes };
            break;
        case "--capacity":
            valid = TryParseCount(value, out var capacity);
            options = options with { QueueCapacity = capacity };
            break;
        case "--batch":
            valid = TryParseCount(value, out var batch);
            options = options with { BatchSize = batch };
            break;
        case "--results":
            resultsPath = value;
            break;
        case "--timeline":
            timelinePath = value;
            break;
        default:
            valid = false;
            break;
    }

    if (!valid)
    {
        Console.Error.WriteLine($"Invalid option '{args[index]} {value}'.");
        Console.Error.WriteLine(usage);
        return 2;
    }
}

try
{
    options.Validate();
}
catch (ArgumentOutOfRangeException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

if (!File.Exists(inputPath))
{
    Console.Error.WriteLine($"Input file '{inputPath}' does not exist.");
    return 2;
}

var windowNanoseconds = checked(windowSeconds * 1_000_000_000);
var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
if (outputDirectory is not null)
{
    Directory.CreateDirectory(outputDirectory);
}

var run = BenchRun.Start(
    new RunInfo("flow", inputPath, windowSeconds, options.Lanes, options.QueueCapacity, options.BatchSize),
    timelinePath);
FlowCounts counts;
using (var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan))
using (var output = new StreamWriter(outputPath, append: false, new UTF8Encoding(false), 1 << 16))
{
    counts = await FlowPipeline.RunAsync(input, output, windowNanoseconds, options);
}

var result = run.Stop(counts.Messages, counts.BytesRead, counts.Bars);
Console.WriteLine(result.Summary());
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"""
      flow         lanes {options.Lanes}, queue capacity {options.QueueCapacity}, batch size {options.BatchSize}
      backpressure reader waited {counts.ReaderWaits:N0} times on a full parse queue
      pools        {counts.RawBatchesCreated:N0} raw + {counts.ParsedBatchesCreated:N0} parsed batches created, {counts.PooledBatchBytes / 1_048_576.0:N1} MiB
      lanes        {string.Join(", ", counts.MessagesPerLane.Select((messages, lane) => $"{lane}: {messages * 100.0 / Math.Max(counts.Messages, 1):N1}%"))}
    """));
if (!string.IsNullOrEmpty(resultsPath))
{
    ResultsCsv.Append(resultsPath, result);
    Console.WriteLine($"Appended results to {resultsPath}");
}

return 0;

static bool TryParseCount(string value, out int count) =>
    int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0;
