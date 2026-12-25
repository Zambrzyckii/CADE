using Cade.Application.Sandbox;
using Docker.DotNet.Models;

namespace Cade.Adapters.Docker;

internal static class DockerContainerFactory
{
    internal const string RoleLabel = "cade.role";
    internal const string RunLabel = "cade.run-id";
    internal const string AgentRoleValue = "agent";
    /// <summary>
    /// The value of <see cref="RoleLabel"/> on an agent container made before 2026-12-16.
    /// The startup sweep still removes such containers for one release, then this value and its filter go.
    /// </summary>
    internal const string RetiredAgentRoleValue = "sandbox";
    internal const string VerifierRoleValue = "verifier";
    internal const string SidecarRoleValue = "sidecar";

    public static CreateContainerParameters Create(SandboxSpec spec, DockerSandboxOptions options)
    {
        var binds = new List<string>();
        if (spec.Workspace is not null)
        {
            binds.Add($"{spec.Workspace.Value}:{SandboxLayout.WorkspacePath}:rw");
        }

        if (spec.Harness is not null)
        {
            binds.Add($"{spec.Harness.Value}:{SandboxLayout.HarnessPath}:ro");
        }

        if (spec.Handoff is not null)
        {
            binds.Add($"{spec.Handoff.Value}:{SandboxLayout.HandoffPath}:rw");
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
            HostConfig = WithLimits(new HostConfig { Binds = binds }, spec.Network, spec.Limits)
        };
    }

    internal static HostConfig WithLimits(HostConfig host, RunNetworkName network, ResourceLimits limits)
    {
        host.NetworkMode = network.Value;
        host.Memory = limits.MemoryBytes;
        host.MemorySwap = limits.MemoryBytes;
        host.NanoCPUs = (long)(limits.Cpus * 1e9);
        host.Init = true;
        return host;
    }

    internal static string RoleValue(SandboxRole role) =>
        role switch
        {
            SandboxRole.Agent => AgentRoleValue,
            SandboxRole.Verifier => VerifierRoleValue,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown sandbox role.")
        };
}
