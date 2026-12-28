using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Application.Outbox;

internal sealed class DoneResults(IReadOnlyDictionary<string, OutboxResult> results) : IOutboxStore
{
    public Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(
        IReadOnlyList<string> keys, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, OutboxResult>>(
            results.Where(entry => keys.Contains(entry.Key)).ToDictionary());

    public Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct) => throw new NotSupportedException();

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
