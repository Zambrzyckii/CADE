using Cade.Application.Ports;

namespace Cade.Application.Runs.Steps;

public sealed class PushBranchStep(IWorkspaceGit git, IRepositoryHost host) : IRunStep
{
    public async Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        var commit = context.Run.Commit ?? throw new InvalidOperationException("The run has no commit to push.");
        await git.PushBranchAsync(
            context.Workspace, commit, host.PushTarget(context.Run.Repository, context.Prepared.Secrets), ct);
        return StepResult.Continue;
    }
}
