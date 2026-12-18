using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface IDeliveryLedger
{
    // The tasks whose pull request is open, so whose merge_state is open.
    Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct);

    // Writes one finished state of a pull request in one transaction. Open changes nothing, and so does a task whose
    // merge_state is no longer open, so a state is recorded once. Merged or Closed sets merge_state, merged_sha (the head
    // when merged) and merge_changed_at. Every merge decision of the task whose decision is null gets merged_as_is when the
    // head equals its reviewed_sha, the commit the review of the proposal saw, merged_after_changes when it differs or
    // reviewed_sha is null, closed when the pull request closed, and decided_at.
    // Closed moves no task that depends on this one. ParkBlockedTasksAsync moves the queued dependents to needs_human.
    // For Merged and Closed the actions are written in the same transaction with the task's current attempt. For Open, and
    // for a state that was already recorded, none is written.
    Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Moves every queued task that has a dependency whose pull request was closed to needs_human, with the reason naming
    // that dependency. It is the one path that parks dependents, and the merge observer calls it once per observation pass.
    // It takes the dependents that were queued at the close and catches a task that was retried or enqueued after the close
    // was recorded. Returns the moved tasks.
    Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct);

    // The merge state of the task, or null when it has no pull request.
    Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct);
}
