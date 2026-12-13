namespace Cade.Adapters.Docker;

public sealed class DockerSandboxOptions
{
    public const string SectionName = "Cade:Docker";

    public string ProxyUrl { get; set; } = "";

    public string ProxyContainer { get; set; } = "";
}
