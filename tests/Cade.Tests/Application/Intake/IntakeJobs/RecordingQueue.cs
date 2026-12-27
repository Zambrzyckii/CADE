using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Queue.Recovery;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Intake.IntakeJobs;

internal sealed class RecordingQueue : ITaskQueue
{
    public List<NewTask> Enqueued { get; } = [];

    public Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct)
    {
        Enqueued.Add(task);
        return Task.FromResult(new EnqueueResult(Key: new TaskKey(Enqueued.Count), Created: true, State: TaskState.Queued));
    }

    public Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct) => throw new NotSupportedException();

    public Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions,
        CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> StopAsync(TaskKey task, int attempt, CancellationToken ct) => throw new NotSupportedException();

    public Task DeliverAsync(
        Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();
}
