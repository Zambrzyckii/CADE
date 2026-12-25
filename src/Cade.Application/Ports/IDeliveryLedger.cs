using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Ports;

public interface IDeliveryLedger
{
    Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct);

    /// <summary>
    /// Writes one finished state of a pull request in one transaction.
    /// Open changes nothing, and neither does a task whose pull request is no longer open, so a state is recorded once.
    /// An open merge decision of the task becomes merged as is when the head is the commit its review saw and no fix was applied.
    /// It becomes merged after changes when the head differs, no reviewed commit is known or the owner applied a fix command.
    /// It becomes closed when the pull request closed.
    /// Closed moves no task that depends on this one, which <see cref="ParkBlockedTasksAsync"/> does.
    /// For Merged and Closed the actions are written in the same transaction with the current attempt of the task.
    /// For Open, and for a state that was already recorded, none is written.
    /// </summary>
    Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    /// <summary>
    /// Every epic that is closed with an approved split and has no action that closes its issue yet, ordered by id.
    /// Its children are the issue tasks whose parent it is, ordered by id.
    /// An issue that the owner added with a Parent line to the epic is one of them.
    /// A child of kind epic is left out, because /approve closes its task without a merge while its own children still run.
    /// The unopened children are those of the approved split whose issue CADE gave up opening, ordered by position.
    /// </summary>
    Task<IReadOnlyList<EpicStatus>> EpicsAsync(CancellationToken ct);

    /// <summary>
    /// The Delivered tasks whose pull request is open and that entered the state before closedBefore, ordered by task id.
    /// A task whose pull request already has a recorded review round is left out, so a window is read once.
    /// ListensToOwner is true when an issue belongs to the task.
    /// </summary>
    Task<IReadOnlyList<ReviewWindow>> ClosedReviewWindowsAsync(DateTimeOffset closedBefore, CancellationToken ct);

    /// <summary>
    /// Records a round in one transaction.
    /// A pull request that already has a round changes nothing and returns Recorded.
    /// A round that is not Started is recorded alone and returns Recorded.
    /// A Started round queues the Delivered task with three more attempts, due now, while its pull request is that one and open.
    /// It also appends the appendix to the spec and makes the external review the continuation source.
    /// The actions are written with the current attempt of the task, and the result is Started.
    /// When the task has moved on, the round stays recorded as not started, no action is written and the result is TaskMovedOn.
    /// </summary>
    Task<ReviewRoundResult> RecordReviewRoundAsync(
        ReviewRound round, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    /// <summary>
    /// Moves every queued task that has a dependency closed without a merge to NeedsHuman, and returns the moved tasks.
    /// That is a dependency whose pull request was closed, or a closed task that never had a pull request.
    /// An epic whose split was approved is such a closed task.
    /// A closed task whose pull request is still open is not one, because a merge closes the issue before the merge is recorded.
    /// The reason names that dependency.
    /// It also catches a task that was retried or enqueued after the close was recorded.
    /// </summary>
    Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct);

    /// <summary>Null when the task has no pull request.</summary>
    Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct);

    /// <summary>
    /// Counts the take most recently decided merge decisions of the repository.
    /// A pull request that was closed or merged after changes is decided too, and counts only in Total.
    /// </summary>
    Task<MergeDecisionCounts> RecentMergeDecisionsAsync(RepositoryId repository, int take, CancellationToken ct);
}
