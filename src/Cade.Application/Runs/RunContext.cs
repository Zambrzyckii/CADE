using Cade.Domain.Agents;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs;

public sealed record RunContext(Run Run, PreparedRun Prepared, RunRequest Request)
{
    public Workspace Workspace => Run.Workspace ?? throw Missing("workspace");

    public AgentTelemetry Agent => Run.Agent ?? throw Missing("agent result");

    private static InvalidOperationException Missing(string fact) =>
        new($"The run has no {fact} yet. An earlier step must record it.");
}
