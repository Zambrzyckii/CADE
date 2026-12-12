namespace Cade.Adapters.Docker;

public sealed class DockerSandboxOptions
{
    public string Network { get; set; } = "";

    public string ProxyUrl { get; set; } = "";
}
