using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IOutboxStore
{
    // Begins a transaction and locks the oldest pending action whose available_at has passed and whose task has no
    // pending action with a lower seq. Returns null when none, with the transaction rolled back. An action whose payload
    // cannot be read is failed in the transaction that read it, so the claim returns the next eligible action.
    Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct);

    // Workspace locations named by push_branch actions of tasks in delivering or needs_human, for the startup sweep.
    Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct);
}
