using System.Globalization;
using Cade.Adapters.Postgres.RoleSettings;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.RoleSettings;

[Trait("Category", "Postgres")]
public sealed class PostgresRoleSettingsStoreTests : IAsyncLifetime
{
    private static readonly TimeSpan LongEnoughForACallThatDoesNotWait = TimeSpan.FromMilliseconds(500);

    private PostgresTestDatabase _database = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_newest_row_of_a_role_is_the_one_stored_last()
    {
        var first = Values(effort: "low");
        var second = Values(effort: "medium");
        var sweep = Values(effort: "max");
        await Store().RecordAsync([Change(AgentRole.Writer, first)], Ct);
        var basis = (await Store().FindNewestAsync(AgentRole.Writer, Ct))!.Id;
        await Store().RecordAsync([Change(AgentRole.Writer, second, basis)], Ct);
        await Store().RecordAsync([Change(AgentRole.Sweep, sweep)], Ct);

        var writer = await Store().FindNewestAsync(AgentRole.Writer, Ct);
        var planner = await Store().FindNewestAsync(AgentRole.Planner, Ct);
        var newest = await Store().ListNewestAsync(Ct);
        var changes = await Store().ListChangesAsync(2, Ct);

        Assert.Equal(second, writer!.Values);
        Assert.Null(planner);
        Assert.Equal(
            [(AgentRole.Writer, second), (AgentRole.Sweep, sweep)],
            newest.OrderBy(row => row.Role).Select(row => (row.Role, row.Values)));
        Assert.Equal([(AgentRole.Sweep, sweep), (AgentRole.Writer, second)], changes.Select(row => (row.Role, row.Values)));
    }

    [Fact]
    public async Task A_change_with_an_old_basis_stores_nothing_at_all()
    {
        await Store().RecordAsync([Change(AgentRole.Writer, Values(effort: "low"))], Ct);

        var result = await Store().RecordAsync(
            [Change(AgentRole.Reviewer, Values()), Change(AgentRole.Writer, Values(effort: "max"))], Ct);

        Assert.Equal(new SettingsWriteResult.Outdated(AgentRole.Writer), result);
        Assert.Null(await Store().FindNewestAsync(AgentRole.Reviewer, Ct));
    }

    [Fact]
    public async Task The_same_values_twice_store_one_row()
    {
        var first = await Store().RecordAsync([Change(AgentRole.Writer, Values(budget: 2))], Ct);
        var second = await Store().RecordAsync([Change(AgentRole.Writer, Values(budget: 2.000000m))], Ct);

        Assert.Equal(new SettingsWriteResult.Written(1), first);
        Assert.Equal(new SettingsWriteResult.Written(0), second);
        Assert.Equal(1L, await CountRowsAsync());
    }

    [Fact]
    public async Task A_save_waits_for_a_write_that_is_not_committed()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await connection.ExecuteAsync(
            """
            insert into role_settings (role, model, effort, max_turns, max_budget_usd, timeout_seconds)
            values ('writer', 'claude-opus-5-6', 'low', 40, 2, 600)
            """,
            transaction: transaction);

        var save = Store().RecordAsync([Change(AgentRole.Writer, Values(effort: "max"))], Ct);
        var ended = await Task.WhenAny(save, Task.Delay(LongEnoughForACallThatDoesNotWait, Ct));
        Assert.NotSame(save, ended);
        await transaction.CommitAsync(Ct);

        Assert.Equal(new SettingsWriteResult.Outdated(AgentRole.Writer), await save);
        Assert.Equal(1L, await CountRowsAsync());
    }

    [Fact]
    public async Task A_stored_budget_reads_back_without_trailing_zeros()
    {
        var values = Values(budget: 1.5m);
        await Store().RecordAsync([Change(AgentRole.Writer, values)], Ct);
        await Store().RecordDefaultsAsync(new Dictionary<AgentRole, RoleValues> { [AgentRole.Writer] = values }, Ct);

        var row = await Store().FindNewestAsync(AgentRole.Writer, Ct);
        var defaults = await Store().ListDefaultsAsync(Ct);

        Assert.Equal("1.5", row!.Values.MaxBudgetUsd.ToString(CultureInfo.InvariantCulture));
        Assert.Equal("1.5", defaults[AgentRole.Writer].MaxBudgetUsd.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Every_row_of_one_save_has_one_time()
    {
        await Store().RecordAsync(
            [Change(AgentRole.Writer, Values()), Change(AgentRole.Reviewer, Values()), Change(AgentRole.Planner, Values())], Ct);

        var rows = await Store().ListNewestAsync(Ct);

        Assert.Equal(3, rows.Count);
        Assert.Single(rows.Select(row => row.ChangedAt).Distinct());
    }

    [Fact]
    public async Task Defaults_are_replaced_and_never_doubled()
    {
        var first = AgentRoles.All.ToDictionary(role => role, _ => Values(budget: 2));
        var second = new Dictionary<AgentRole, RoleValues>(first) { [AgentRole.Planner] = Values(budget: 3) };
        await Store().RecordDefaultsAsync(first, Ct);

        await Store().RecordDefaultsAsync(second, Ct);

        Assert.Equal(second, await Store().ListDefaultsAsync(Ct));
    }

    private static RoleValues Values(string effort = "high", decimal budget = 2) => new(
        Model: "claude-opus-5-6", Effort: effort, MaxTurns: 40, MaxBudgetUsd: budget, TimeoutSeconds: 600);

    private static NewRoleValues Change(AgentRole role, RoleValues values, long? basis = null) => new(role, basis, values);

    private PostgresRoleSettingsStore Store() => new(_database.DataSource);

    private async Task<long> CountRowsAsync()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<long>("select count(*) from role_settings");
    }
}
