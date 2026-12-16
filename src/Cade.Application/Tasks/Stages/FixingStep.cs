using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks.Stages;

public sealed class FixingStep(RunService runs, IHandoffStore handoffs, IWorkspaceStore workspaces, ILogger<FixingStep> logger) : ITaskStep
{
    public TaskState Handles => TaskState.Fixing;

    public async Task<TaskStepResult> RunAsync(Attempt attempt, CancellationToken ct)
    {
        var head = attempt.LatestRun ?? throw new InvalidOperationException("The attempt has no run to fix.");
        var workspace = head.Workspace ?? throw new InvalidOperationException("The head run left no workspace to continue from.");
        var commit = head.Commit ?? throw new InvalidOperationException("The head run made no commit to continue from.");
        var brief = attempt.FixBrief ?? throw new InvalidOperationException("The fixing step needs a fix brief.");
        var task = attempt.Task;

        var round = ++attempt.FixRounds;
        var request = new RunRequest(RunKind.Fix, task.Spec, task.Repository, task.BaseBranch)
        {
            Fix = new FixInput(workspace, commit, brief, handoffs.Read(head.Record.Identity.Run)),
            Sequence = attempt.Continues is null ? round : round + 1,
        };

        RunReport report;
        try
        {
            report = await runs.RunAsync(request, ct);
        }
        catch (InvalidInputException error)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error before fix round {round}: {error.Message}");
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
        return TaskStepResult.To(TaskState.Verifying);
    }

    private void ReleaseQuietly(Workspace workspace)
    {
        try
        {
            workspaces.Release(workspace);
        }
        catch (Exception exception)
        {
            Log.GitDirectoryReleaseFailed(logger, workspace.Location.Value, exception.Message);
        }
    }
}
