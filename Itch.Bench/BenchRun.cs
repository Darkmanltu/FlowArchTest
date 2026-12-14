using System.Diagnostics;

namespace Itch.Bench;

public sealed class BenchRun
{
    public static readonly TimeSpan DefaultSampleInterval = TimeSpan.FromMilliseconds(10);

    private readonly RunInfo _info;
    private readonly string? _timelinePath;
    private readonly BenchEnvironment _environment;
    private readonly long _inputBytes;
    private readonly Process _process;
    private readonly MemorySampler _sampler;
    private readonly DateTime _startedUtc;
    private readonly TimeSpan _startCpu;
    private readonly int _startGen0;
    private readonly int _startGen1;
    private readonly int _startGen2;
    private readonly TimeSpan _startPause;
    private readonly long _startAllocated;
    private readonly long _startTimestamp;
    private bool _stopped;

    private BenchRun(RunInfo info, string? timelinePath, TimeSpan sampleInterval)
    {
        _info = info;
        _timelinePath = timelinePath;
        _environment = BenchEnvironment.Capture();
        _inputBytes = File.Exists(info.InputPath) ? new FileInfo(info.InputPath).Length : 0;
        _process = Process.GetCurrentProcess();
        _sampler = new MemorySampler(sampleInterval);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        _sampler.Start();
        _startedUtc = DateTime.UtcNow;
        _process.Refresh();
        _startCpu = _process.TotalProcessorTime;
        _startGen0 = GC.CollectionCount(0);
        _startGen1 = GC.CollectionCount(1);
        _startGen2 = GC.CollectionCount(2);
        _startPause = GC.GetTotalPauseDuration();
        _startAllocated = GC.GetTotalAllocatedBytes(precise: true);
        _startTimestamp = Stopwatch.GetTimestamp();
    }

    public static BenchRun Start(RunInfo info, string? timelinePath = null, TimeSpan? sampleInterval = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        return new BenchRun(info, timelinePath, sampleInterval ?? DefaultSampleInterval);
    }

    public RunResult Stop(long messages, long bytesRead, long bars)
    {
        var elapsed = Stopwatch.GetElapsedTime(_startTimestamp);
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - _startAllocated;
        if (_stopped)
        {
            throw new InvalidOperationException("Run already stopped.");
        }

        _stopped = true;
        var gen0 = GC.CollectionCount(0) - _startGen0;
        var gen1 = GC.CollectionCount(1) - _startGen1;
        var gen2 = GC.CollectionCount(2) - _startGen2;
        var pause = GC.GetTotalPauseDuration() - _startPause;
        _process.Refresh();
        var cpu = _process.TotalProcessorTime - _startCpu;
        var peakWorkingSet = _process.PeakWorkingSet64;

        _sampler.Stop();
        if (_timelinePath is not null)
        {
            TimelineCsv.Write(_timelinePath, _sampler.Samples);
        }

        _sampler.Dispose();
        _process.Dispose();

        return new RunResult(
            _info,
            _environment,
            _startedUtc,
            _inputBytes,
            messages,
            bytesRead,
            bars,
            elapsed,
            cpu,
            allocated,
            gen0,
            gen1,
            gen2,
            pause,
            peakWorkingSet,
            _sampler.PeakManagedHeapBytes,
            _sampler.PeakWorkingSetBytes);
    }
}
