using System.Globalization;
using System.Text;

namespace Itch.Bench;

public static class TimelineCsv
{
    public const string Header = "elapsed_ms,managed_heap_bytes,working_set_bytes";

    public static void Write(string path, ReadOnlySpan<MemorySample> samples)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(false));
        writer.WriteLine(Header);
        foreach (var sample in samples)
        {
            writer.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"{sample.ElapsedMilliseconds:0.###},{sample.ManagedHeapBytes},{sample.WorkingSetBytes}"));
        }
    }
}
