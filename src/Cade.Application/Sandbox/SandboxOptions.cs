namespace Cade.Application.Sandbox;

public sealed class SandboxOptions
{
    public const string SectionName = "Cade:Sandbox";

    public string Image { get; set; } = "";
    public long MemoryBytes { get; set; }
    public double Cpus { get; set; }

    public ResourceLimits ToLimits() => new(MemoryBytes, Cpus);
}
