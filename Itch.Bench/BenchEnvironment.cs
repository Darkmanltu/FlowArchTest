using System.Reflection;
using System.Runtime;
using System.Runtime.InteropServices;

namespace Itch.Bench;

public sealed record BenchEnvironment(
    string Runtime,
    bool ServerGc,
    string GcLatencyMode,
    int ProcessorCount,
    string OperatingSystem,
    string GitCommit)
{
    public static BenchEnvironment Capture() => new(
        RuntimeInformation.FrameworkDescription,
        GCSettings.IsServerGC,
        GCSettings.LatencyMode.ToString(),
        Environment.ProcessorCount,
        RuntimeInformation.OSDescription,
        ReadGitCommit());

    private static string ReadGitCommit()
    {
        var version = typeof(BenchEnvironment).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        var separator = version?.IndexOf('+') ?? -1;
        if (version is null || separator < 0 || separator == version.Length - 1)
        {
            return "unknown";
        }

        var commit = version[(separator + 1)..];
        return commit.Length > 12 ? commit[..12] : commit;
    }
}
