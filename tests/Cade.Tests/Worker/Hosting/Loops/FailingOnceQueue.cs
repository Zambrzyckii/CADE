using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Ports.Tasks;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Queue.Recovery;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Worker.Hosting.Loops;

internal sealed class FailingOnceQueue : ITaskQueue
{
    private readonly TaskCompletionSource _reapedAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _reaps;

    public int Reaps => Volatile.Read(ref _reaps);

    public Task ReapedAgain => _reapedAgain.Task;

    public Task<IReadOnlyList<ReapedTask>> ReapAsync(CancellationToken ct)
    {
        if (Interlocked.Increment(ref _reaps) == 1)
        {
            return Task.FromException<IReadOnlyList<ReapedTask>>(new InvalidOperationException("The database is gone."));
        }

        _reapedAgain.TrySetResult();
        return Task.FromResult<IReadOnlyList<ReapedTask>>([]);
    }

    public Task<Claim?> ClaimAsync(string holder, TimeSpan duration, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RenewAsync(Lease lease, TimeSpan duration, CancellationToken ct) => throw new NotSupportedException();

    public Task TransitionAsync(
        Lease lease, TaskState from, TaskState to, string? reason, IReadOnlyList<NewOutboxAction> actions,
        CancellationToken ct) =>
        throw new NotSupportedException();

    public Task DeliverAsync(
        Lease lease, MergeProposal? proposal, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task ProposeSplitAsync(
        Lease lease, SplitDecision split, string reason, IReadOnlyList<NewOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<EnqueueResult> EnqueueAsync(NewTask task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TaskState> RequeueAsync(
        Lease lease, TaskState from, string reason, TimeSpan delay, bool spendsAttempt, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<TransitionResult> RetryAsync(TaskId task, CancellationToken ct) => throw new NotSupportedException();

    public Task<TransitionResult> StopAsync(TaskKey task, int attempt, CancellationToken ct) => throw new NotSupportedException();
}
