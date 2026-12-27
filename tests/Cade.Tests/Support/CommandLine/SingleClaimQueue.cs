using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Queue.Recovery;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Support.CommandLine;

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
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions,
        CancellationToken ct) =>
        Task.CompletedTask;

    public Task DeliverAsync(
        Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        Task.CompletedTask;

    public Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        Task.CompletedTask;

    public Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> StopAsync(TaskKey task, int attempt, CancellationToken ct) => throw new NotSupportedException();
}
