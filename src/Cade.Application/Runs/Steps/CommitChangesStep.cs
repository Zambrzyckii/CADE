using Cade.Application.Ports.Repositories;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class CommitChangesStep(IWorkspaceGit git, TimeProvider clock) : IRunStep
{
    public Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        var run = context.Run;
        var commit = git.CommitChanges(context.Workspace, run.Spec.Title, context.Prepared.Author, clock.GetUtcNow());
        if (commit is null)
        {
            return Task.FromResult(StepResult.Finish(RunOutcome.NoChanges));
        }

        run.RecordCommit(commit);
        return Task.FromResult(StepResult.Continue);
    }
}
