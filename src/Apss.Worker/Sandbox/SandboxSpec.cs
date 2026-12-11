namespace Apss.Worker.Sandbox;

public sealed record SandboxSpec(
    string Name,
    string Image,
    IReadOnlyList<string> Command,
    string WorkspaceHostPath,
    string? HarnessHostPath,
    IReadOnlyDictionary<string, string> Environment,
    string Network,
    long MemoryBytes,
    double Cpus,
    IReadOnlyDictionary<string, string> Labels);
