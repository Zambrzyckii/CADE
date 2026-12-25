using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports.Tasks;

public interface IOutboxStore
{
    Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct);

    /// <summary>A key with no done action is absent.</summary>
    Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(IReadOnlyList<string> keys, CancellationToken ct);

    Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct);

    Task<int> EnqueueForIssueAsync(IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);

    Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);
}
