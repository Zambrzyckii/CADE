using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface ITaskQueue
{
    // Inserts the task, its parent and its dependencies in one transaction. A task that already exists for the same
    // source and external id comes back with Created false and nothing is written. Throws InvalidInputException when a
    // dependency or the parent is unknown or a feature depends on no spec task, and then nothing is inserted.
    Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct);

    // Takes the queued task with the highest priority, then the oldest, whose available_at has passed and whose every
    // dependency is merged. Returns null when there is none.
    Task<Claim?> ClaimAsync(string owner, TimeSpan duration, CancellationToken ct);

    // Extends the lease. Throws LeaseLostException when the lease is no longer held, whatever leased state the task is in.
    Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct);

    // Moves the task and writes the outbox actions in one transaction, so both happen or neither does. Leaving the
    // leased states clears the lease. Throws LeaseLostException, and writes no action, when the lease is no longer held.
    Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Below the attempt limit the task is queued again after the delay. At the limit it goes to needs_human.
    // Returns the new state. Throws LeaseLostException when the lease is no longer held.
    Task<TaskState> RequeueAsync(Lease lease, TaskState from, string reason, TimeSpan delay, CancellationToken ct);

    // Queues the task again at once after a graceful stop and raises max_attempt by one in the same update, so the stop
    // spends no attempt and never sends the task to needs_human. Throws LeaseLostException when the lease is no longer held.
    Task<TaskState> RequeueStoppedAsync(Lease lease, TaskState from, string reason, CancellationToken ct);

    // Takes every task whose lease has expired. The attempt is unchanged and the lease is cleared.
    Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct);

    // Moves a needs_human task back to queued with three more attempts. Any other state is left alone.
    Task<RetryResult> RetryAsync(TaskId task, CancellationToken ct);

    Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct);

    // The tasks whose pull request is open, so whose merge_state is open.
    Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct);

    // Writes one finished state of a pull request in one transaction. Open changes nothing, and so does a task whose
    // merge_state is no longer open, so a state is recorded once. Merged or Closed sets merge_state, merged_sha (the head
    // when merged) and merge_changed_at. Every merge decision of the task without a verdict gets merged_as_is when the
    // head equals pushed_sha, merged_after_changes when it differs, closed when the pull request closed, and decided_at.
    // Closed also moves every queued task that depends on this one to needs_human. Returns the ids of the moved tasks.
    Task<IReadOnlyList<TaskId>> RecordPullRequestStateAsync(long taskId, PullRequestState state, CancellationToken ct);

    // Moves every queued task that has a dependency whose pull request was closed to needs_human, with the reason naming
    // that dependency. It catches a task that was retried or enqueued after the close was recorded. Returns the moved tasks.
    Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct);
}
