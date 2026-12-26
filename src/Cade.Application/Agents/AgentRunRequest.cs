using Cade.Application.Runs.Events;
using Cade.Application.Sandbox;
using Cade.Application.Sandbox.Mounts;
using Cade.Application.Verification;
using Cade.Domain.Harness;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Workspaces;

namespace Cade.Application.Agents;

public sealed record AgentRunRequest(
    RunId Run,
    RunKind Kind,
    string Prompt,
    WorkspaceLocation? Workspace,
    HarnessLocation Harness,
    SecretSet Secrets,
    ImageReference Image,
    AgentProfile Profile,
    ProjectName Project,
    IReadOnlyList<SidecarDefinition> Sidecars,
    HandoffLocation? Handoff,
    RunEventPublisher Events);
