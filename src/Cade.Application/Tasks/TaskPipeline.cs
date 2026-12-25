using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Application.Tasks.Stages;
using Cade.Application.Telemetry;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Tasks;

public sealed class TaskPipeline(
    ITaskQueue queue, IEnumerable<ITaskStage> stages, IWorkspaceStore workspaces, ISecretStore secrets,
    ILogger<TaskPipeline> logger)
{
    private readonly Dictionary<TaskState, ITaskStage> _stages = stages.ToDictionary(step => step.State);

    /// <summary>
    /// Returns the state the task was left in, or null when the lease was lost.
    /// Without the secrets the redactor of the first statements turns every text into WithheldReason.
    /// A stop hands back its constant reason unredacted, so that it stays readable then.
    /// </summary>
    public async Task<TaskState?> RunAsync(Claim claim, CancellationToken ct)
    {
        var attempt = new Attempt(claim);
        var redact = SecretRedaction.For(secrets, SecretRedaction.WithheldReason);
        var state = TaskState.Running;
        try
        {
            while (state.IsLeased)
            {
                var step = _stages.GetValueOrDefault(state)
                    ?? throw new InvalidOperationException($"No task stage is registered for state {state}.");
                using var span = Spans.StartStage(state);
                state = await Spans.InsideAsync(span, async () =>
                {
                    var result = await step.RunAsync(attempt, ct);
                    return await WriteAsync(attempt, state, result, redact, ct);
                }, ct);
                Spans.EndStage(span, state);
            }

            return state;
        }
        catch (LeaseLostException exception)
        {
            return await RecoverAsync(attempt, state, exception, redact, stopped: false);
        }
        catch (OperationCanceledException exception) when (ct.IsCancellationRequested)
        {
            return await RecoverAsync(attempt, state, exception, redact, stopped: true);
        }
        catch (Exception exception)
        {
            return await RecoverAsync(attempt, state, exception, redact, stopped: false);
        }
        finally
        {
            ReleaseUnlessDelivering(attempt, state);
        }
    }

    /// <summary>
    /// Every write uses CancellationToken.None, because a settled outcome must never be lost to a stop.
    /// A requeue leaves the task queued or in needs_human, so it ends the attempt.
    /// </summary>
    private async Task<TaskState> WriteAsync(
        Attempt attempt, TaskState state, StageResult result, Func<string, string> redact, CancellationToken ct)
    {
        switch (result)
        {
            case StageResult.Cancelled cancelled when !ct.IsCancellationRequested:
                return await queue.RequeueAsync(
                    attempt.Lease, state, redact(cancelled.Reason), cancelled.Delay, spendsAttempt: true,
                    CancellationToken.None);
            case StageResult.Requeue requeue:
                var reason = requeue is StageResult.Cancelled ? requeue.Reason : redact(requeue.Reason);
                return await queue.RequeueAsync(
                    attempt.Lease, state, reason, requeue.Delay, requeue.SpendsAttempt, CancellationToken.None);
            case StageResult.Deliver:
                await queue.DeliverAsync(
                    attempt.Lease, attempt.Proposal, DeliveryActions.For(attempt), CancellationToken.None);
                return TaskState.Delivering;
            case StageResult.Propose propose:
                await queue.ProposeSplitAsync(
                    attempt.Lease, propose.Split, redact(propose.Reason), propose.Actions, CancellationToken.None);
                return TaskState.AwaitingDecision;
            case StageResult.Transition transition:
                await queue.TransitionAsync(
                    lease: attempt.Lease, from: state, to: transition.Next,
                    reason: transition.Reason is null ? null : redact(transition.Reason), actions: transition.Actions,
                    ct: CancellationToken.None);
                return transition.Next;
            default:
                throw new InvalidOperationException($"Unknown stage result {result.GetType().Name}.");
        }
    }

    /// <summary>
    /// Every hand-back uses CancellationToken.None, because a cancelled attempt must still be handed back.
    /// A stop requeues the task with spendsAttempt false, so it costs no attempt.
    /// </summary>
    private async Task<TaskState?> RecoverAsync(
        Attempt attempt, TaskState state, Exception exception, Func<string, string> redact, bool stopped)
    {
        switch (exception)
        {
            case LeaseLostException:
                Log.AttemptLeaseLost(logger, attempt.Lease.TaskKey, state);
                return null;
            case OperationCanceledException when stopped:
                return await HandBackAsync(
                    attempt, state, () => queue.RequeueAsync(
                        attempt.Lease, state, new StageResult.Cancelled().Reason, TimeSpan.Zero, spendsAttempt: false,
                        CancellationToken.None));
            default:
                var text = redact(exception.Message);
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
    }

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
        await queue.TransitionAsync(
            lease: attempt.Lease, from: state, to: TaskState.NeedsHuman, reason: reason, actions: [], ct: CancellationToken.None);
        return TaskState.NeedsHuman;
    }

    private void ReleaseUnlessDelivering(Attempt attempt, TaskState state)
    {
        if (state == TaskState.Delivering || attempt.LatestRun is not { Outcome: RunOutcome.Committed, Workspace: { } workspace })
        {
            return;
        }

        if (WorkspaceCleanup.TryDeleteGitDirectory(workspaces, workspace) is { } failure)
        {
            Log.GitDirectoryReleaseFailed(logger: logger, location: workspace.Location.Value, error: failure);
        }
    }
}
