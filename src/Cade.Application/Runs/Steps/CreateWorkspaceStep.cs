using Cade.Application.Ports;
using Cade.Application.Workspaces;

namespace Cade.Application.Runs.Steps;

public sealed class CreateWorkspaceStep(IWorkspaceStore workspaces, IRepositoryHost host) : IRunStep
{
    public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        var run = context.Run;
        var start = context.Request.Fix is { } fix ? new WorkspaceStart(fix.Head, fix.Commit) : null;
        var workspace = await workspaces.CreateAsync(
            new WorkspaceRequest(run.Id, run.Repository, host.CloneUrl(run.Repository), run.BaseBranch, run.Branch, start), ct);
        run.AttachWorkspace(workspace);
        return StepResult.Continue;
    }
}
