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

    // Writes one finished state of a pull request in one transaction.
    // Open changes nothing.
    // A task whose merge_state is no longer open changes nothing either, so a state is recorded once.
    // Merged or Closed sets merge_state, merged_sha (the head when merged) and merge_changed_at.
    // Every merge decision of the task whose decision is null gets merged_as_is when the head equals its reviewed_sha, the
    // commit the review of the proposal saw, and the owner applied no fix command on the task.
    // Such a decision gets merged_after_changes when the head differs, reviewed_sha is null or a fix command was applied.
    // Such a decision gets closed when the pull request closed.
    // Every such decision also gets decided_at.
    // Closed moves no task that depends on this one.
    // ParkBlockedTasksAsync moves the queued dependents to needs_human.
    // For Merged and Closed the actions are written in the same transaction with the task's current attempt.
    // For Open, and for a state that was already recorded, none is written.
    Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Every epic task that is closed with an approved split and has no close_issue action yet, by id.
    // Its children are the issue tasks whose parent it is, by id.
    // An issue that the owner added with a Parent line to the epic is one of them.
    // A child of kind epic is left out, because /approve closes its task without a merge while its own children still run.
    // The unopened children are those of the approved split whose create_issue action failed or was skipped, by position.
    Task<IReadOnlyList<EpicStatus>> EpicsAsync(CancellationToken ct);

    // The tasks in delivered whose pull request is open and whose state_since is before closedBefore, by task id.
    // A task that has a review_rounds row for its pull request number is left out, so a window is read once.
    // ReviewWindow.ListensToOwner is true when an issue belongs to the task.
    Task<IReadOnlyList<ReviewWindow>> ClosedReviewWindowsAsync(DateTimeOffset closedBefore, CancellationToken ct);

    // Records a round in one transaction, with the review_rounds row first.
    // A pull request that already has a row changes nothing and returns Recorded.
    // A round that is not Started writes the row alone and returns Recorded.
    // A Started round moves the task from delivered to queued with three more attempts, available now, while its pull
    // request is still that one and open.
    // The same update appends the appendix to the spec and sets continuation_source to external_review.
    // The actions are written with the task's current attempt, and the result is Started.
    // When the task has moved on, the row stays with started false, no action is written and the result is TaskMovedOn.
    Task<ReviewRoundResult> RecordReviewRoundAsync(
        ReviewRound round, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    // Moves every queued task that has a dependency closed without a merge to needs_human.
    // That is a dependency whose pull request was closed, or a closed task that never had a pull request.
    // An epic whose split was approved is such a closed task.
    // A closed task whose merge_state is still open is not one, because a merge closes the issue before the observer
    // records the merge.
    // The reason names that dependency.
    // It is the one path that parks dependents.
    // The merge observer calls it once per observation pass.
    // It takes the dependents that were queued at the close.
    // It also catches a task that was retried or enqueued after the close was recorded.
    // Returns the moved tasks.
    Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct);

    // The merge state of the task, or null when it has no pull request.
    Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct);

    // Counts the last take merge decisions of the repository that are decided, newest first by decided_at and then by id.
    // A pull request that was closed or merged after changes is decided too, and only merged_as_is counts as merged as is.
    Task<MergeDecisionCounts> RecentMergeDecisionsAsync(RepositoryId repository, int take, CancellationToken ct);
}
