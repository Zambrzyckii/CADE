using Cade.Application.Ports;

namespace Cade.Application.Runs.Steps;

public sealed class PushBranchStep(IWorkspaceGit git, IRepositoryHost host) : IRunStep
{
    public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        await git.PushBranchAsync(context.Workspace, host.PushTarget(context.Run.Repository, context.Prepared.Secrets), ct);
        return StepResult.Continue;
    }
}
