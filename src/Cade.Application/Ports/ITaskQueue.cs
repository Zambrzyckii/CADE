using Cade.Application.Outbox;
using Cade.Application.Queue;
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

    // Takes every task whose lease has expired. The attempt is unchanged and the lease is cleared.
    Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct);

    // Moves a needs_human task back to queued with three more attempts. Any other state is left alone.
    Task<RetryResult> RetryAsync(TaskId task, CancellationToken ct);

    Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct);
}
