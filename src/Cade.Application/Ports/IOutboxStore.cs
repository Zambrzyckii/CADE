using Cade.Application.Outbox;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IOutboxStore
{
    /// <summary>
    /// Claims the oldest pending action that is due and has no earlier pending action of the same task, issue or finding.
    /// Returns null when there is none, and then holds nothing.
    /// An action whose payload cannot be read is failed, and the claim goes on to the next one.
    /// </summary>
    Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct);

    /// <summary>The results of the done actions among the keys, by key. A key with no done action is absent.</summary>
    Task<IReadOnlyDictionary<string, OutboxResult>> ResultsOfAsync(IReadOnlyList<string> keys, CancellationToken ct);

    /// <summary>The workspaces that a push action of a task in Delivering or NeedsHuman names.</summary>
    Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct);

    /// <summary>
    /// Writes the actions of an issue in one transaction, each after the earlier actions of that issue.
    /// The key of an action is <see cref="OutboxKeys.ForIssue"/>, and an action whose key exists is left out.
    /// Returns how many it wrote.
    /// </summary>
    Task<int> EnqueueForIssueAsync(IssueKey issue, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);

    /// <summary>
    /// Writes actions of a task without a lease, in one transaction, each after the earlier actions of that task.
    /// It writes nothing unless the task is in expected at attempt, and then returns TaskMovedOn with the current state.
    /// The key of an action is <see cref="OutboxKeys.For"/>, and an action whose key exists is left out.
    /// Written carries how many it wrote.
    /// Throws InvalidOperationException when no task has the key.
    /// </summary>
    Task<OutboxWriteResult> EnqueueForTaskAsync(
        TaskKey task, int attempt, TaskState expected, IReadOnlyList<PurposedOutboxAction> actions, CancellationToken ct);
}
