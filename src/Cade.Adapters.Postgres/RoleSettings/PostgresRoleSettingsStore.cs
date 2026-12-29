using Cade.Adapters.Postgres.Connection;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Ports.Runs;
using Npgsql;

namespace Cade.Adapters.Postgres.RoleSettings;

internal sealed class PostgresRoleSettingsStore(NpgsqlDataSource dataSource) : IRoleSettingsStore
{
    public async Task<StoredRoleValues?> FindNewestAsync(AgentRole role, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        return await RoleSettingsSql.FindNewestAsync(connection, transaction: null, role, ct);
    }

    public async Task<IReadOnlyList<StoredRoleValues>> ListNewestAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        return await RoleSettingsSql.ListNewestAsync(connection, ct);
    }

    public async Task<IReadOnlyList<StoredRoleValues>> ListChangesAsync(int take, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        return await RoleSettingsSql.ListChangesAsync(connection, take, ct);
    }

    public async Task<SettingsWriteResult> RecordAsync(IReadOnlyList<NewRoleValues> changes, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await RoleSettingsSql.LockAsync(connection, transaction, ct);

        var written = 0;

        foreach (var change in changes)
        {
            var newest = await RoleSettingsSql.FindNewestAsync(connection, transaction, change.Role, ct);

            if (newest?.Values == change.Values)
            {
                continue;
            }

            if (newest?.Id != change.Basis)
            {
                await transaction.RollbackAsync(ct);
                return new SettingsWriteResult.Outdated(change.Role);
            }

            await RoleSettingsSql.RecordChangeAsync(connection, transaction, change.Role, change.Values, ct);
            written++;
        }

        await transaction.CommitAsync(ct);
        return new SettingsWriteResult.Written(written);
    }

    public async Task<IReadOnlyDictionary<AgentRole, RoleValues>> ListDefaultsAsync(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        return await RoleSettingsSql.ListDefaultsAsync(connection, ct);
    }

    public async Task RecordDefaultsAsync(IReadOnlyDictionary<AgentRole, RoleValues> defaults, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        foreach (var (role, values) in defaults)
        {
            await RoleSettingsSql.RecordDefaultAsync(connection, transaction, role, values, ct);
        }

        await transaction.CommitAsync(ct);
    }
}
