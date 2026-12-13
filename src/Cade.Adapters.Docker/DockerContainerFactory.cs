using Cade.Application.Sandbox;
using Docker.DotNet.Models;

namespace Cade.Adapters.Docker;

internal static class DockerContainerFactory
{
    internal const string RoleLabel = "cade.role";
    internal const string RunLabel = "cade.run-id";
    internal const string AgentRoleValue = "sandbox";
    internal const string VerifierRoleValue = "verifier";
    internal const string SidecarRoleValue = "sidecar";

    public static CreateContainerParameters Create(SandboxSpec spec, DockerSandboxOptions options)
    {
        var binds = new List<string> { $"{spec.Workspace.Value}:{SandboxLayout.WorkspacePath}:rw" };
        if (spec.Harness is not null)
        {
            binds.Add($"{spec.Harness.Value}:{SandboxLayout.HarnessPath}:ro");
        }

        var environment = new Dictionary<string, string>(spec.Command.Environment);
        foreach (var (name, value) in ProxyEnvironment.For(options.ProxyUrl))
        {
            environment[name] = value;
        }

        return new CreateContainerParameters
        {
            Name = spec.Name.Value,
            Image = spec.Image.Value,
            Cmd = [.. spec.Command.Arguments],
            Env = [.. environment.Select(e => $"{e.Key}={e.Value}")],
            Labels = new Dictionary<string, string>
            {
                [RunLabel] = spec.Run.Value,
                [RoleLabel] = RoleValue(spec.Role)
            },
            Tty = false,
            HostConfig = new HostConfig
            {
                Binds = binds,
                NetworkMode = spec.Network.Value,
                Memory = spec.Limits.MemoryBytes,
                MemorySwap = spec.Limits.MemoryBytes,
                NanoCPUs = (long)(spec.Limits.Cpus * 1e9),
                Init = true
            }
        };
    }

    internal static string RoleValue(SandboxRole role) =>
        role switch
        {
            SandboxRole.Agent => AgentRoleValue,
            SandboxRole.Verifier => VerifierRoleValue,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown sandbox role.")
        };
}
