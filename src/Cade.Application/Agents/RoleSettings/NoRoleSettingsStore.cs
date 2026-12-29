using Cade.Application.Ports.Runs;

namespace Cade.Application.Agents.RoleSettings;

public sealed class NoRoleSettingsStore : IRoleSettingsStore
{
    public Task<StoredRoleValues?> FindNewestAsync(AgentRole role, CancellationToken ct) =>
        Task.FromResult<StoredRoleValues?>(null);

    public Task<IReadOnlyList<StoredRoleValues>> ListNewestAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StoredRoleValues>>([]);

    public Task<IReadOnlyList<StoredRoleValues>> ListChangesAsync(int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StoredRoleValues>>([]);

    public Task<SettingsWriteResult> RecordAsync(IReadOnlyList<NewRoleValues> changes, CancellationToken ct) =>
        Task.FromResult<SettingsWriteResult>(new SettingsWriteResult.Written(Count: 0));

    public Task<IReadOnlyDictionary<AgentRole, RoleValues>> ListDefaultsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<AgentRole, RoleValues>>(new Dictionary<AgentRole, RoleValues>());

    public Task RecordDefaultsAsync(IReadOnlyDictionary<AgentRole, RoleValues> defaults, CancellationToken ct) =>
        Task.CompletedTask;
}
