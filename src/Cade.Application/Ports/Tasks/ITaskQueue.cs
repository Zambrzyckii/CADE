using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Queue.Recovery;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Ports.Tasks;

/// <summary>
/// Every member that takes a lease throws <see cref="LeaseLostException"/> and writes nothing when the lease is no longer held.
/// </summary>
public interface ITaskQueue
{
    /// <summary>
    /// A task that already exists for the same source and external id comes back, and nothing is written.
    /// <see cref="EnqueueResult.Created"/> is then false.
    /// </summary>
    Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct);

    /// <summary>
    /// <see cref="QueuedTask.Labels"/> are the labels stored when the task was added, not the live ones of the issue.
    /// </summary>
    Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct);

    Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct);

    Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct);

    Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct);

    Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct);

    /// <summary>Throws InvalidOperationException and writes nothing when the review run has no recorded verdict.</summary>
    Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    /// <summary>Throws InvalidOperationException and writes nothing when the plan run has no recorded split.</summary>
    Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);
}
