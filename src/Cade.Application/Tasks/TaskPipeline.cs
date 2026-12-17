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
    // handed back and a settled outcome must never be lost to a stop. A stop hands the task back with RequeueAsync and
    // spendsAttempt false, which spends no attempt. A Cancelled result with no stop pending spends the attempt although its
    // SpendsAttempt is false, so a stage that returns it for its own reason cannot retry for free.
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
                switch (result)
                {
                    case StageResult.Cancelled cancelled when !ct.IsCancellationRequested:
                        return await queue.RequeueAsync(
                            attempt.Lease, state, Redact(cancelled.Reason), cancelled.Delay, spendsAttempt: true,
                            CancellationToken.None);
                    case StageResult.Requeue requeue:
                        // A stop writes its constant reason as it is, so it stays readable when the secrets cannot be loaded.
                        var reason = requeue is StageResult.Cancelled ? requeue.Reason : Redact(requeue.Reason);
                        return await queue.RequeueAsync(
                            attempt.Lease, state, reason, requeue.Delay, requeue.SpendsAttempt, CancellationToken.None);
                    case StageResult.Deliver:
                        await queue.DeliverAsync(
                            attempt.Lease, attempt.Proposal, DeliveryActions.For(attempt), CancellationToken.None);
                        state = TaskState.Delivering;
                        break;
                    case StageResult.Transition transition:
                        await queue.TransitionAsync(
                            attempt.Lease, state, transition.Next, transition.Reason is null ? null : Redact(transition.Reason),
                            transition.Actions, CancellationToken.None);
                        state = transition.Next;
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown stage result {result.GetType().Name}.");
                }
            }

            return state;
        }
        catch (LeaseLostException)
        {
            Log.AttemptLeaseLost(logger, attempt.Lease.TaskKey, state);
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return await HandBackAsync(
                attempt, state, () => queue.RequeueAsync(
                    attempt.Lease, state, new StageResult.Cancelled().Reason, TimeSpan.Zero, spendsAttempt: false,
                    CancellationToken.None));
        }
        catch (Exception exception)
        {
            var text = SecretRedaction.For(secrets, exception.GetType().Name)(exception.Message);
            Log.AttemptFailed(logger, attempt.Lease.TaskKey, state, text);
            return await HandBackAsync(attempt, state, () => exception switch
            {
                TransientException => queue.RequeueAsync(
                    attempt.Lease, state, $"transient failure: {text}", ImplementTransitions.ErrorRetryDelay,
                    spendsAttempt: true, CancellationToken.None),
                EnvironmentException => NeedsHumanAsync(attempt, state, text),
                _ => attempt.AgentStarted
                    ? NeedsHumanAsync(attempt, state, $"orchestrator error: {text}")
                    : queue.RequeueAsync(
                        attempt.Lease, state, $"orchestrator error before the agent: {text}",
                        ImplementTransitions.ErrorRetryDelay, spendsAttempt: true, CancellationToken.None),
            });
        }
        finally
        {
            ReleaseUnlessDelivering(attempt, state);
        }
    }

    private string Redact(string reason) => SecretRedaction.For(secrets, SecretRedaction.WithheldReason)(reason);

    private async Task<TaskState?> HandBackAsync(Attempt attempt, TaskState state, Func<Task<TaskState>> write)
    {
        try
        {
            return await write();
        }
        catch (LeaseLostException)
        {
            Log.AttemptLeaseLost(logger, attempt.Lease.TaskKey, state);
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
