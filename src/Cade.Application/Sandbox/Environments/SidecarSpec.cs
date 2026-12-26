using Cade.Domain.Runs;

namespace Cade.Application.Sandbox.Environments;

public sealed record SidecarSpec(
    SandboxName Name,
    RunId Run,
    RunNetworkName Network,
    string Alias,
    ImageReference Image,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> Ready,
    IReadOnlyList<string> Tmpfs,
    ResourceLimits Limits);
