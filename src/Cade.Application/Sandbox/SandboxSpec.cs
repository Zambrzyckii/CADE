using Cade.Application.Sandbox.Environments;
using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Sandbox;

public sealed record SandboxSpec(
    SandboxName Name,
    RunId Run,
    ImageReference Image,
    SandboxCommand Command,
    WorkspaceLocation? Workspace,
    HarnessLocation? Harness,
    ResourceLimits Limits,
    RunNetworkName Network,
    SandboxRole Role,
    HandoffLocation? Handoff = null);
