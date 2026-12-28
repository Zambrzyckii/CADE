using Cade.Application.Delivery;
using Cade.Application.Delivery.Epics;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Outbox;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Outbox.PullRequests;

internal sealed class FixedStateLedger : IDeliveryLedger
{
    public TaskState? State { get; set; }

    public Task<TaskState?> FindTaskStateAsync(
        RepositoryId repository, PullRequestNumber pullRequest, CancellationToken ct) => Task.FromResult(State);

    public Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<EpicStatus>> EpicsAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<ReviewWindow>> ClosedReviewWindowsAsync(DateTimeOffset closedBefore, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<ReviewRoundResult> RecordReviewRoundAsync(
        ReviewRound round, string appendix, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct) => throw new NotSupportedException();

    public Task<MergeDecisionCounts> RecentMergeDecisionsAsync(RepositoryId repository, int take, CancellationToken ct) =>
        throw new NotSupportedException();
}
