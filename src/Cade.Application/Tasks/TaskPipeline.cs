using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks;

public sealed class TaskPipeline(
    ITaskQueue queue, IEnumerable<ITaskStage> stages, IWorkspaceStore workspaces, ISecretStore secrets, ILogger<TaskPipeline> logger)
{
    private readonly Dictionary<TaskState, ITaskStage> _stages = stages.ToDictionary(step => step.State);

    // Runs the attempt until the task leaves the leased states. Returns the state the task was left in, or null when the
    // lease was lost. Every write to the queue uses CancellationToken.None, because a cancelled attempt must still be
    // handed back and a settled outcome must never be lost to a stop. A stop hands the task back with RequeueStoppedAsync,
    // which spends no attempt.
    public async Task<TaskState?> RunAsync(Claim claim, CancellationToken ct)
    {
        var attempt = new Attempt(claim);
        var state = TaskState.Running;
        try
        {
            while (state.IsLeased)
            {
                var step = _stages.GetValueOrDefault(state)
                    ?? throw new InvalidOperationException($"No task stage is registered for state {state}.");
                var result = await step.RunAsync(attempt, ct);
                if (result == StageResult.Cancelled && ct.IsCancellationRequested)
                {
                    return await queue.RequeueStoppedAsync(attempt.Lease, state, result.Reason!, CancellationToken.None);
                }

                if (result.Actions.Count > 0 && result.Next is TaskState.Queued or TaskState.Delivering)
                {
                    throw new InvalidOperationException(
                        $"A stage result for {result.Next} must carry no actions, found {result.Actions.Count}.");
                }

                var reason = result.Reason is null ? null : SecretRedaction.For(secrets, SecretRedaction.WithheldReason)(result.Reason);
                if (result.Next == TaskState.Queued)
                {
                    return await queue.RequeueAsync(attempt.Lease, state, reason!, result.RetryDelay, CancellationToken.None);
                }

                if (result.Next == TaskState.Delivering)
                {
                    await queue.DeliverAsync(attempt.Lease, attempt.Proposal, DeliveryActions.For(attempt), CancellationToken.None);
                }
                else
                {
                    await queue.TransitionAsync(attempt.Lease, state, result.Next, reason, result.Actions, CancellationToken.None);
                }

                state = result.Next;
            }

            return state;
        }
        catch (LeaseLostException)
        {
            Log.AttemptLeaseLost(logger, attempt.Lease.TaskId, state);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return await HandBackAsync(
                attempt, state, () => queue.RequeueStoppedAsync(
                    attempt.Lease, state, StageResult.Cancelled.Reason!, CancellationToken.None));
        }
        catch (Exception exception)
        {
            var text = SecretRedaction.For(secrets, exception.GetType().Name)(exception.Message);
            Log.AttemptFailed(logger, attempt.Lease.TaskId, state, text);
            return await HandBackAsync(attempt, state, () => exception switch
            {
                TransientException => queue.RequeueAsync(
                    attempt.Lease, state, $"transient failure: {text}", ImplementTransitions.ErrorRetryDelay,
                    CancellationToken.None),
                EnvironmentException => NeedsHumanAsync(attempt, state, text),
                _ => attempt.AgentStarted
                    ? NeedsHumanAsync(attempt, state, $"orchestrator error: {text}")
                    : queue.RequeueAsync(
                        attempt.Lease, state, $"orchestrator error before the agent: {text}",
                        ImplementTransitions.ErrorRetryDelay, CancellationToken.None),
            });
        }
        finally
        {
            ReleaseUnlessDelivering(attempt, state);
        }
    }

    private async Task<TaskState?> HandBackAsync(Attempt attempt, TaskState state, Func<Task<TaskState>> write)
    {
        try
        {
            return await write();
        }
        catch (LeaseLostException)
        {
            Log.AttemptLeaseLost(logger, attempt.Lease.TaskId, state);
            return null;
        }
    }

    private async Task<TaskState> NeedsHumanAsync(Attempt attempt, TaskState state, string reason)
    {
        await queue.TransitionAsync(attempt.Lease, state, TaskState.NeedsHuman, reason, [], CancellationToken.None);
        return TaskState.NeedsHuman;
    }

    private void ReleaseUnlessDelivering(Attempt attempt, TaskState state)
    {
        if (state == TaskState.Delivering || attempt.LatestRun is not { Outcome: RunOutcome.Committed, Workspace: { } workspace })
        {
            return;
        }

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
