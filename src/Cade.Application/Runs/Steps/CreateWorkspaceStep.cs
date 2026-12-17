using Cade.Application.Ports;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Runs.Steps;

public sealed class CreateWorkspaceStep(IWorkspaceStore workspaces, IRepositoryHost host) : IRunStep
{
    public async Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var run = context.Run;
        var request = context.Request;
        var start = request is FixRequest { Fix: var fix } ? new WorkspaceStart(fix.Source, fix.Commit) : null;
        var pullRequest = request is ContinueRequest { Continue: var continued }
            ? new PullRequestStart(continued.LastPushed)
            : null;
        Workspace workspace;
        try
        {
            workspace = await workspaces.CreateAsync(
                new WorkspaceRequest(run.Id, run.Repository, host.CloneUrl(run.Repository), run.BaseBranch, run.Branch, start, pullRequest), ct);
        }
        catch (StateChangedException refused) when (pullRequest is not null)
        {
            context.WorkspaceRefusal = refused.Message;
            return StepResult.Finish(RunOutcome.OrchestratorError, refused.Message);
        }

        run.AttachWorkspace(workspace);
        return StepResult.Continue;
    }
}
