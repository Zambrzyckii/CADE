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
        WorkspaceOrigin origin = request switch
        {
            ImplementRequest => new WorkspaceOrigin.FromBase(),
            FixRequest { Fix: var fix } => new WorkspaceOrigin.FromWorkspace(fix.Source, fix.Commit),
            ContinueRequest { Continue: var continued } => new WorkspaceOrigin.FromBranch(continued.LastPushed),
            _ => throw new InvalidOperationException($"Unknown run request {request.GetType().Name}."),
        };
        Workspace workspace;
        try
        {
            workspace = await workspaces.CreateAsync(
                new WorkspaceRequest(
                    Run: run.Id,
                    Repository: run.Repository,
                    CloneUrl: host.CloneUrl(run.Repository),
                    BaseBranch: run.BaseBranch,
                    Branch: run.Branch,
                    Origin: origin),
                ct);
        }
        catch (StateChangedException refused) when (origin is WorkspaceOrigin.FromBranch)
        {
            return StepResult.Finish(RunOutcome.BranchMoved, refused.Message);
        }

        run.AttachWorkspace(workspace);
        return StepResult.Continue;
    }
}
