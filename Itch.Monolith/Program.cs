using System.Globalization;
using System.Text;
using Itch.Bench;
using Itch.Monolith;

const string usage =
    "Usage: Itch.Monolith <itch-file> <output.csv> <window-seconds> [--results path] [--timeline path]";

if (args.Length < 3 || (args.Length - 3) % 2 != 0 ||
    !ulong.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var windowSeconds) ||
    windowSeconds == 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

var inputPath = args[0];
var outputPath = args[1];
string? resultsPath = Path.Combine("output", "results.csv");
string? timelinePath = null;
for (var index = 3; index < args.Length; index += 2)
{
    switch (args[index])
    {
        case "--results":
            resultsPath = args[index + 1];
            break;
        case "--timeline":
            timelinePath = args[index + 1];
            break;
        default:
            Console.Error.WriteLine($"Unknown option '{args[index]}'.");
            Console.Error.WriteLine(usage);
            return 2;
    }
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

var run = BenchRun.Start(new RunInfo("monolith", inputPath, windowSeconds), timelinePath);
RunCounts counts;
using (var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.SequentialScan))
using (var output = new StreamWriter(outputPath, append: false, new UTF8Encoding(false), 1 << 16))
{
    counts = MonolithRunner.Run(input, output, windowNanoseconds);
}

var result = run.Stop(counts.Messages, counts.BytesRead, counts.Bars);
Console.WriteLine(result.Summary());
if (!string.IsNullOrEmpty(resultsPath))
{
    ResultsCsv.Append(resultsPath, result);
    Console.WriteLine($"Appended results to {resultsPath}");
}

return 0;
