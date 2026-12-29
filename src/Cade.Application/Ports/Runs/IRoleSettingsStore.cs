using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;

namespace Cade.Application.Ports.Runs;

public interface IRoleSettingsStore
{
    // Null when the role has no row.
    Task<StoredRoleValues?> FindNewestAsync(AgentRole role, CancellationToken ct);

    Task<IReadOnlyList<StoredRoleValues>> ListNewestAsync(CancellationToken ct);

    // Newest first.
    Task<IReadOnlyList<StoredRoleValues>> ListChangesAsync(int take, CancellationToken ct);

    // All of the changes are stored, or none.
    Task<SettingsWriteResult> RecordAsync(IReadOnlyList<NewRoleValues> changes, CancellationToken ct);

    Task<IReadOnlyDictionary<AgentRole, RoleValues>> ListDefaultsAsync(CancellationToken ct);

    Task RecordDefaultsAsync(IReadOnlyDictionary<AgentRole, RoleValues> defaults, CancellationToken ct);
}
