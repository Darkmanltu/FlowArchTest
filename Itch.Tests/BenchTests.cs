using Itch.Bench;
using Xunit;

namespace Itch.Tests;

public sealed class BenchTests
{
    private const int TenMebibytes = 10 * 1024 * 1024;

    [Fact]
    public void CountsAllocationsOnOtherThreads()
    {
        var run = BenchRun.Start(new RunInfo("test", "missing.itch", 60));
        var thread = new Thread(() => GC.KeepAlive(new byte[TenMebibytes]));
        thread.Start();
        thread.Join();

        var result = run.Stop(messages: 1, bytesRead: 1, bars: 1);

        Assert.True(result.AllocatedBytes >= TenMebibytes);
    }

    [Fact]
    public void SamplerSeesPeakManagedHeap()
    {
        var run = BenchRun.Start(new RunInfo("test", "missing.itch", 60));
        var held = new byte[64 * 1024 * 1024];
        Array.Fill(held, (byte)1);
        Thread.Sleep(100);

        var result = run.Stop(messages: 0, bytesRead: 0, bars: 0);
        GC.KeepAlive(held);

        Assert.True(result.PeakManagedHeapBytes >= held.Length);
        Assert.True(result.PeakWorkingSetBytes >= held.Length);
        Assert.True(result.Elapsed >= TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public void WritesTimelineFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bench-timeline-{Guid.NewGuid():N}.csv");
        try
        {
            var run = BenchRun.Start(new RunInfo("test", "missing.itch", 60), path, TimeSpan.FromMilliseconds(5));
            Thread.Sleep(60);
            run.Stop(0, 0, 0);

            var lines = File.ReadAllLines(path);
            Assert.Equal(TimelineCsv.Header, lines[0]);
            Assert.True(lines.Length > 3);
            Assert.All(lines.Skip(1), line => Assert.Equal(3, line.Split(',').Length));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SamplerHalvesSamplesWhenFull()
    {
        using var sampler = new MemorySampler(TimeSpan.FromMilliseconds(1), capacity: 8);
        sampler.Start();
        Thread.Sleep(100);
        sampler.Stop();

        var samples = sampler.Samples.ToArray();
        Assert.InRange(samples.Length, 2, 8);
        Assert.True(sampler.CurrentInterval > TimeSpan.FromMilliseconds(1));
        Assert.True(samples.Zip(samples.Skip(1)).All(pair => pair.First.ElapsedMilliseconds <= pair.Second.ElapsedMilliseconds));
    }

    [Fact]
    public void ResultsCsvHeaderAndRowsLineUp()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bench-results-{Guid.NewGuid():N}.csv");
        try
        {
            ResultsCsv.Append(path, Result(new RunInfo("monolith", @"C:\data\day,1.itch", 60)));
            ResultsCsv.Append(path, Result(new RunInfo("flow", "day.itch", 60, Lanes: 4, QueueCapacity: 64, BatchSize: 1024)));

            var lines = File.ReadAllLines(path);
            Assert.Equal(3, lines.Length);
            Assert.Equal(string.Join(',', ResultsCsv.Columns), lines[0]);

            var monolith = SplitCsv(lines[1]);
            var flow = SplitCsv(lines[2]);
            Assert.Equal(ResultsCsv.Columns.Count, monolith.Count);
            Assert.Equal(ResultsCsv.Columns.Count, flow.Count);
            Assert.Equal("day,1.itch", Column(monolith, "input_file"));
            Assert.Equal("", Column(monolith, "lanes"));
            Assert.Equal("4", Column(flow, "lanes"));
            Assert.Equal("1024", Column(flow, "batch_size"));
            Assert.Equal("500000", Column(flow, "messages_per_sec"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    public void EscapesCsvValues(string value, string expected)
    {
        Assert.Equal(expected, ResultsCsv.Escape(value));
    }

    [Fact]
    public void CapturesEnvironment()
    {
        var environment = BenchEnvironment.Capture();

        Assert.Equal(Environment.ProcessorCount, environment.ProcessorCount);
        Assert.False(string.IsNullOrWhiteSpace(environment.Runtime));
        Assert.False(string.IsNullOrWhiteSpace(environment.GitCommit));
    }

    private static RunResult Result(RunInfo info) => new(
        info,
        BenchEnvironment.Capture(),
        new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc),
        InputBytes: 1_000,
        Messages: 1_000_000,
        BytesRead: 1_000,
        Bars: 10,
        Elapsed: TimeSpan.FromSeconds(2),
        CpuTime: TimeSpan.FromSeconds(1),
        AllocatedBytes: 4_096,
        Gen0Collections: 1,
        Gen1Collections: 0,
        Gen2Collections: 0,
        GcPause: TimeSpan.FromMilliseconds(5),
        PeakWorkingSetBytes: 1,
        PeakManagedHeapBytes: 1,
        PeakSampledWorkingSetBytes: 1);

    private static string Column(IReadOnlyList<string> row, string name) =>
        row[ResultsCsv.Columns.ToList().IndexOf(name)];

    private static List<string> SplitCsv(string line)
    {
        var values = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (quoted && character == '"' && index + 1 < line.Length && line[index + 1] == '"')
            {
                current.Append('"');
                index++;
            }
            else if (character == '"')
            {
                quoted = !quoted;
            }
            else if (character == ',' && !quoted)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        values.Add(current.ToString());
        return values;
    }
}
