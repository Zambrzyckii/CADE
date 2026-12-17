using Cade.Application.Agents;
using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record RunContext(Run Run, PreparedRun Prepared, RunRequest Request, AgentProfile Profile)
{
    // Set when a continuation's workspace was refused, so the task stage can tell a refusal from a transient failure.
    public string? WorkspaceRefusal { get; set; }

    public Workspace Workspace => Run.Workspace ?? throw Missing("workspace");

    public AgentTelemetry Telemetry => Run.Telemetry ?? throw Missing("agent result");

    private static InvalidOperationException Missing(string fact) =>
        new($"The run has no {fact} yet. An earlier step must record it.");
}
