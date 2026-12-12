using Cade.Application.Ports;
using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class CommitChangesStep(IWorkspaceGit git, ICommitAuthorSource authors, TimeProvider clock) : IRunStep
{
    public Task<StepResult> ExecuteAsync(RunContext context, CancellationToken ct)
    {
        var run = context.Run;
        var commit = git.CommitChanges(context.Workspace, run.Task.Title, authors.Read(), clock.GetUtcNow());
        if (commit is null)
        {
            return Task.FromResult(StepResult.Finish(RunOutcome.NoChanges));
        }

        run.RecordCommit(commit);
        return Task.FromResult(StepResult.Continue);
    }
}
