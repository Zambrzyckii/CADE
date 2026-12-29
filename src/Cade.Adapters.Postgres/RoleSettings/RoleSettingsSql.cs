using System.Globalization;
using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Npgsql;

namespace Cade.Adapters.Postgres.RoleSettings;

internal static class RoleSettingsSql
{
    private const string SettingsTable = "role_settings";
    private const string DefaultsTable = "role_defaults";
    private const decimal OneThatDropsTrailingZeros = 1.0000000000000000000000000000m;

    public static async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct)
    {
        await connection.ExecuteAsync("""lock table role_settings in share row exclusive mode""", args: null, transaction, ct);
    }

    public static async Task<StoredRoleValues?> FindNewestAsync(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, AgentRole role, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<RoleSettingsRow>(
            """
            select id, role, model, effort, max_turns, max_budget_usd, timeout_seconds, changed_at
            from role_settings
            where role = @role
            order by id desc
            limit 1
            """,
            new { role = AgentRoleNames.Name(role) },
            transaction,
            ct);
        return row is null ? null : ToStored(row);
    }

    public static async Task<IReadOnlyList<StoredRoleValues>> ListNewestAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<RoleSettingsRow>(
            """
            select distinct on (role) id, role, model, effort, max_turns, max_budget_usd, timeout_seconds, changed_at
            from role_settings
            order by role, id desc
            """,
            args: null,
            transaction: null,
            ct);
        return [.. rows.Select(ToStored)];
    }

    public static async Task<IReadOnlyList<StoredRoleValues>> ListChangesAsync(
        NpgsqlConnection connection, int take, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<RoleSettingsRow>(
            """
            select id, role, model, effort, max_turns, max_budget_usd, timeout_seconds, changed_at
            from role_settings
            order by id desc
            limit @take
            """,
            new { take },
            transaction: null,
            ct);
        return [.. rows.Select(ToStored)];
    }

    public static async Task RecordChangeAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, AgentRole role, RoleValues values, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            insert into role_settings (role, model, effort, max_turns, max_budget_usd, timeout_seconds)
            values (@role, @model, @effort, @maxTurns, @maxBudgetUsd, @timeoutSeconds)
            """,
            Parameters(role, values),
            transaction,
            ct);
    }

    public static async Task<IReadOnlyDictionary<AgentRole, RoleValues>> ListDefaultsAsync(
        NpgsqlConnection connection, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<RoleDefaultRow>(
            """select role, model, effort, max_turns, max_budget_usd, timeout_seconds from role_defaults""",
            args: null,
            transaction: null,
            ct);
        return rows.ToDictionary(row => StoredRole(table: DefaultsTable, key: row.Role, word: row.Role), ToValues);
    }

    public static async Task RecordDefaultAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, AgentRole role, RoleValues values, CancellationToken ct)
    {
        await connection.ExecuteAsync(
            """
            insert into role_defaults (role, model, effort, max_turns, max_budget_usd, timeout_seconds)
            values (@role, @model, @effort, @maxTurns, @maxBudgetUsd, @timeoutSeconds)
            on conflict (role) do update set
                model = excluded.model, effort = excluded.effort, max_turns = excluded.max_turns,
                max_budget_usd = excluded.max_budget_usd, timeout_seconds = excluded.timeout_seconds, recorded_at = now()
            """,
            Parameters(role, values),
            transaction,
            ct);
    }

    private static StoredRoleValues ToStored(RoleSettingsRow row)
    {
        var values = new RoleValues(
            Model: row.Model,
            Effort: row.Effort,
            MaxTurns: row.MaxTurns,
            MaxBudgetUsd: WithoutTrailingZeros(row.MaxBudgetUsd),
            TimeoutSeconds: row.TimeoutSeconds);

        var role = StoredRole(table: SettingsTable, key: row.Id.ToString(CultureInfo.InvariantCulture), word: row.Role);

        return new StoredRoleValues(Id: row.Id, Role: role, Values: values, ChangedAt: TaskSql.ToUtc(row.ChangedAt));
    }

    private static AgentRole StoredRole(string table, string key, string word) =>
        AgentRoleNames.TryParse(word, out var role)
            ? role
            : throw TaskSql.Unknown(table: table, key: key, column: "role", value: word);

    private static object Parameters(AgentRole role, RoleValues values) => new
    {
        role = AgentRoleNames.Name(role),
        model = values.Model,
        effort = values.Effort,
        maxTurns = values.MaxTurns,
        maxBudgetUsd = values.MaxBudgetUsd,
        timeoutSeconds = values.TimeoutSeconds,
    };

    private static RoleValues ToValues(RoleDefaultRow row) => new(
        Model: row.Model,
        Effort: row.Effort,
        MaxTurns: row.MaxTurns,
        MaxBudgetUsd: WithoutTrailingZeros(row.MaxBudgetUsd),
        TimeoutSeconds: row.TimeoutSeconds);

    private static decimal WithoutTrailingZeros(decimal stored) => stored / OneThatDropsTrailingZeros;
}
