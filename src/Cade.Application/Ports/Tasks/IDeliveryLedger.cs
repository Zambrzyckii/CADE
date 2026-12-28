using Cade.Application.Delivery;
using Cade.Application.Delivery.Epics;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Ports.Tasks;

public interface IDeliveryLedger
{
    Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct);

    /// <summary>
    /// <see cref="PullRequestState.Closed"/> moves no task that depends on this one.
    /// <see cref="ParkBlockedTasksAsync"/> does that.
    /// </summary>
    Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    Task<IReadOnlyList<EpicStatus>> EpicsAsync(CancellationToken ct);

    Task<IReadOnlyList<ReviewWindow>> ClosedReviewWindowsAsync(DateTimeOffset closedBefore, CancellationToken ct);

    Task<ReviewRoundResult> RecordReviewRoundAsync(
        ReviewRound round, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct);

    Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct);

    // Null when the task has no pull request.
    Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct);

    // Null when no task has this pull request.
    Task<TaskState?> FindTaskStateAsync(RepositoryId repository, PullRequestNumber pullRequest, CancellationToken ct);

    Task<MergeDecisionCounts> RecentMergeDecisionsAsync(RepositoryId repository, int take, CancellationToken ct);
}
