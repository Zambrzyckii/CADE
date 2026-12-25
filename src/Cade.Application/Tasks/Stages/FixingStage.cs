using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Fix;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks.Stages;

public sealed class FixingStage(
    RunService runs, IHandoffStore handoffs, IWorkspaceStore workspaces, ILogger<FixingStage> logger) : ITaskStage
{
    public TaskState State => TaskState.Fixing;

    public async Task<StageResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.RequiredLatestRun;
        var workspace = head.Workspace ?? throw new InvalidOperationException("The head run left no workspace to continue from.");
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to continue from.");
        var brief = attempt.RequiredFixBrief;
        var task = attempt.Task;

        var round = ++attempt.FixRounds;
        var request = new FixRequest(
            Spec: task.Spec,
            Repository: task.Repository,
            BaseBranch: task.BaseBranch,
            Lease: attempt.Lease,
            Fix: new FixInput(
                Source: workspace, Commit: commit, Failure: brief, Handoff: handoffs.Read(head.Record.Identity.Run)),
            Round: attempt.NextSequence(RunKind.Fix, round));

        RunServiceResult ran;
        try
        {
            ran = await runs.RunAsync(request, ct);
        }
        catch (InvalidInputException error)
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman, $"orchestrator error before fix round {round}: {error.Message}");
        }

        if (ran is not RunServiceResult.Finished { Report: var report })
        {
            return ran is RunServiceResult.OversizedPrompt oversized
                ? new StageResult.Transition(
                    TaskState.NeedsHuman, $"orchestrator error before fix round {round}: {oversized.Problem}")
                : throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");
        }

        if (FollowUpTransitions.TryFail(report, $"fix round {round}", out var failure))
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
        return new StageResult.Transition(TaskState.Verifying);
    }

    private void ReleaseQuietly(Workspace workspace)
    {
        if (WorkspaceCleanup.TryDeleteGitDirectory(workspaces, workspace) is { } failure)
        {
            Log.GitDirectoryReleaseFailed(logger: logger, location: workspace.Location.Value, error: failure);
        }
    }
}
