namespace Cade.Adapters.Local.Harness.Sidecars;

internal sealed class SidecarsDocument
{
    public required List<SidecarDocument> Sidecars { get; init; }
}

internal sealed class SidecarDocument
{
    public string Name { get; init; } = "";

    public string Image { get; init; } = "";

    public Dictionary<string, string> Environment { get; init; } = [];

    public List<string> Ready { get; init; } = [];

    public List<string> Tmpfs { get; init; } = [];

    public long MemoryBytes { get; init; }

    public double Cpus { get; init; }

    public required ConnectionDocument Connection { get; init; }
}

internal sealed class ConnectionDocument
{
    public string Variable { get; init; } = "";

    public string Value { get; init; } = "";
}
