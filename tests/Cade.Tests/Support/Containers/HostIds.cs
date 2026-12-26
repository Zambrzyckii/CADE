using System.Globalization;

namespace Cade.Tests.Support.Containers;

public static class HostIds
{
    public static int Uid { get; } = Read("Uid:");
    public static int Gid { get; } = Read("Gid:");

    private static int Read(string key)
    {
        var line = File.ReadLines("/proc/self/status").First(l => l.StartsWith(key, StringComparison.Ordinal));
        return int.Parse(line[key.Length..].Split('\t', StringSplitOptions.RemoveEmptyEntries)[0], CultureInfo.InvariantCulture);
    }
}
