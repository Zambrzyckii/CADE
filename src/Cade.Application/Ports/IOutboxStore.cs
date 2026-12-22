using Cade.Application.Outbox;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IOutboxStore
{
    // Begins a transaction and locks the oldest pending action whose available_at has passed and whose task, issue or
    // finding has no pending action with a lower seq. Returns null when none, with the transaction rolled back. An action
    // whose payload cannot be read is failed in the transaction that read it, so the claim returns the next eligible action.
    Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct);

    // The results of the done actions among the keys, by key. A key with no done action is absent.
    Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(IReadOnlyList<string> keys, CancellationToken ct);

    // Workspace locations named by push_branch actions of tasks in delivering or needs_human, for the startup sweep.
    Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct);

    // Actions of an issue row. One transaction that locks the issues row with select ... for update and gives each new
    // row the next seq after the issue's highest. Keys OutboxKeys.ForIssue, ON CONFLICT (idempotency_key) DO NOTHING.
    // Returns how many rows it inserted.
    Task<int> EnqueueForIssueAsync(IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);

    // Actions of a task, written without a lease. One transaction that locks the task row with select ... for update,
    // inserts nothing unless the task is in expected at attempt, and gives each new row the next seq after the task's
    // highest. Keys OutboxKeys.For(task, attempt, type, purpose), ON CONFLICT DO NOTHING. Returns Written with how many rows it
    // inserted, or TaskMovedOn with the current state when the task moved on. Throws InvalidOperationException
    // when no task has the key.
    Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);
}
