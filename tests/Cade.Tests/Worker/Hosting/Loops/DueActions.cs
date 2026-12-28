using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Worker.Hosting.Loops;

internal sealed class DueActions(int count) : IOutboxStore
{
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _claims;

    public int Claims => Volatile.Read(ref _claims);

    public Task Drained => _drained.Task;

    public Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct)
    {
        var claim = Interlocked.Increment(ref _claims);
        if (claim <= count)
        {
            return Task.FromResult<IOutboxClaim?>(new UnhandledClaim(claim));
        }

        _drained.TrySetResult();
        return Task.FromResult<IOutboxClaim?>(null);
    }

    public Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
        IReadOnlyList<string> keys, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<int> EnqueueForIssueAsync(
        IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<ItemWriteResult> EnqueueForItemAsync(
        RepositoryItemId item, PurposedOutboxAction action, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct) =>
        throw new NotSupportedException();
}
