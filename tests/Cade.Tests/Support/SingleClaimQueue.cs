using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Support;

internal sealed class SingleClaimQueue(Claim claim) : ITaskQueue
{
    private readonly TaskCompletionSource _drained = new();
    private int _claims;

    public Task Drained => _drained.Task;

    public Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct)
    {
        if (Interlocked.Increment(ref _claims) == 1)
        {
            return Task.FromResult<Claim?>(claim);
        }

        _drained.TrySetResult();
        return Task.FromResult<Claim?>(null);
    }

    public Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct) => Task.CompletedTask;

    public Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        Task.CompletedTask;

    public Task DeliverAsync(Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TaskState?> StateOfAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<OpenDelivery>> OpenDeliveriesAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task RecordPullRequestStateAsync(
        TaskKey task, PullRequestSnapshot state, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<BlockedTask>> ParkBlockedTasksAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<IssueTask>> IssueTasksAsync(RepositoryId repository, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IssueKey> RecordIssueAsync(RepositoryId repository, IssueNumber number, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<TransitionResult> CloseAsync(TaskKey task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> ApplyCommandAsync(
        OwnerCommand command, string appendix, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<PullRequestState?> MergeStateOfAsync(TaskKey task, CancellationToken ct) => throw new NotSupportedException();
}
