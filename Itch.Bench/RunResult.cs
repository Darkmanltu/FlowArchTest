using System.Globalization;

namespace Itch.Bench;

public sealed record RunResult(
    RunInfo Info,
    BenchEnvironment Environment,
    DateTime StartedUtc,
    long InputBytes,
    long Messages,
    long BytesRead,
    long Bars,
    TimeSpan Elapsed,
    TimeSpan CpuTime,
    long AllocatedBytes,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections,
    TimeSpan GcPause,
    long PeakWorkingSetBytes,
    long PeakManagedHeapBytes,
    long PeakSampledWorkingSetBytes)
{
    public double MessagesPerSecond => PerSecond(Messages);

    public double MebibytesPerSecond => PerSecond(BytesRead) / 1_048_576;

    public double CpuPercent => Ratio(CpuTime) * 100;

    public double GcPausePercent => Ratio(GcPause) * 100;

    public string Summary() => string.Create(CultureInfo.InvariantCulture, $"""
        {Info.Architecture}: {Messages:N0} messages, {Bars:N0} bars in {Elapsed.TotalSeconds:N2} s
          throughput   {MessagesPerSecond:N0} msg/s, {MebibytesPerSecond:N1} MiB/s
          cpu          {CpuTime.TotalSeconds:N2} s ({CpuPercent:N0}% of one core)
          allocated    {AllocatedBytes / 1_048_576.0:N1} MiB
          gc           gen0 {Gen0Collections}, gen1 {Gen1Collections}, gen2 {Gen2Collections}, pause {GcPause.TotalMilliseconds:N0} ms ({GcPausePercent:N1}%)
          peak memory  working set {PeakWorkingSetBytes / 1_048_576.0:N1} MiB, managed heap {PeakManagedHeapBytes / 1_048_576.0:N1} MiB
        """);

    private double PerSecond(long value) => Elapsed > TimeSpan.Zero ? value / Elapsed.TotalSeconds : 0;

    private double Ratio(TimeSpan value) => Elapsed > TimeSpan.Zero ? value / Elapsed : 0;
}
