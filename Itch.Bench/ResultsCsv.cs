using System.Globalization;
using System.Text;

namespace Itch.Bench;

public static class ResultsCsv
{
    public static readonly IReadOnlyList<string> Columns =
    [
        "started_utc",
        "architecture",
        "input_file",
        "input_bytes",
        "messages",
        "bytes_read",
        "bars",
        "window_seconds",
        "lanes",
        "queue_capacity",
        "batch_size",
        "elapsed_ms",
        "messages_per_sec",
        "mib_per_sec",
        "cpu_ms",
        "cpu_percent",
        "allocated_bytes",
        "gen0",
        "gen1",
        "gen2",
        "gc_pause_ms",
        "gc_pause_percent",
        "peak_working_set_bytes",
        "peak_managed_heap_bytes",
        "peak_sampled_working_set_bytes",
        "runtime",
        "server_gc",
        "gc_latency_mode",
        "processor_count",
        "os",
        "git_commit"
    ];

    public static void Append(string path, RunResult result)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        var writeHeader = !File.Exists(path) || new FileInfo(path).Length == 0;
        using var writer = new StreamWriter(path, append: true, new UTF8Encoding(false));
        if (writeHeader)
        {
            writer.WriteLine(string.Join(',', Columns));
        }

        writer.WriteLine(FormatRow(result));
    }

    public static string FormatRow(RunResult result)
    {
        var info = result.Info;
        var environment = result.Environment;
        string[] values =
        [
            result.StartedUtc.ToString("O", CultureInfo.InvariantCulture),
            info.Architecture,
            Path.GetFileName(info.InputPath),
            Number(result.InputBytes),
            Number(result.Messages),
            Number(result.BytesRead),
            Number(result.Bars),
            Number(info.WindowSeconds),
            Optional(info.Lanes),
            Optional(info.QueueCapacity),
            Optional(info.BatchSize),
            Number(result.Elapsed.TotalMilliseconds),
            Number(result.MessagesPerSecond),
            Number(result.MebibytesPerSecond),
            Number(result.CpuTime.TotalMilliseconds),
            Number(result.CpuPercent),
            Number(result.AllocatedBytes),
            Number(result.Gen0Collections),
            Number(result.Gen1Collections),
            Number(result.Gen2Collections),
            Number(result.GcPause.TotalMilliseconds),
            Number(result.GcPausePercent),
            Number(result.PeakWorkingSetBytes),
            Number(result.PeakManagedHeapBytes),
            Number(result.PeakSampledWorkingSetBytes),
            environment.Runtime,
            environment.ServerGc ? "true" : "false",
            environment.GcLatencyMode,
            Number(environment.ProcessorCount),
            environment.OperatingSystem,
            environment.GitCommit
        ];

        return string.Join(',', values.Select(Escape));
    }

    public static string Escape(string value) =>
        value.AsSpan().IndexOfAny(",\"\r\n") >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Optional(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
}
