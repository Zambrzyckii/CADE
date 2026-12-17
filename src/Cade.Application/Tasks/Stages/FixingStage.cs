using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks.Stages;

public sealed class FixingStage(RunService runs, IHandoffStore handoffs, IWorkspaceStore workspaces, ILogger<FixingStage> logger) : ITaskStage
{
    public TaskState State => TaskState.Fixing;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.LatestRun ?? throw new InvalidOperationException("The attempt has no run to fix.");
        var workspace = head.Workspace ?? throw new InvalidOperationException("The head run left no workspace to continue from.");
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to continue from.");
        var brief = attempt.FixBrief ?? throw new InvalidOperationException("The fixing stage needs a fix brief.");
        var task = attempt.Task;

        var round = ++attempt.FixRounds;
        var request = new FixRequest(
            task.Spec,
            task.Repository,
            task.BaseBranch,
            new FixInput(Source: workspace, Commit: commit, Failure: brief, Handoff: handoffs.Read(head.Record.Identity.Run)),
            Round: attempt.Continues is null ? round : round + 1);

        RunServiceResult ran;
        try
        {
            ran = await runs.RunAsync(request, ct);
        }
        catch (InvalidInputException error)
        {
            return StageResult.To(TaskState.NeedsHuman, $"orchestrator error before fix round {round}: {error.Message}");
        }

        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return ran is RunServiceResult.OversizedPrompt oversized
                ? StageResult.To(TaskState.NeedsHuman, $"orchestrator error before fix round {round}: {oversized.Problem}")
                : throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");
        }

        if (FollowUpTransitions.FailureOf(report, $"fix round {round}") is { } failure)
        {
            if (report is { Outcome: RunOutcome.Committed, Workspace: { } fixWorkspace })
            {
                ReleaseQuietly(fixWorkspace);
            }

            return failure;
        }

        attempt.Fixes.Add(report);
        attempt.FixBrief = null;
        ReleaseQuietly(workspace);
        return StageResult.To(TaskState.Verifying);
    }

    private void ReleaseQuietly(Workspace workspace)
    {
        try
        {
            workspaces.DeleteGitDirectory(workspace);
        }
        catch (Exception exception)
        {
            Log.GitDirectoryReleaseFailed(logger, workspace.Location.Value, exception.Message);
        }
    }
}
