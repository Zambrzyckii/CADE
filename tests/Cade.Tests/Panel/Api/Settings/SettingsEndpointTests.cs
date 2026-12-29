using System.Net.Http.Json;
using Cade.Adapters.Postgres.RoleSettings;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Panel.Api.Settings;
using Dapper;

namespace Cade.Tests.Panel.Api.Settings;

[Trait("Category", "Postgres")]
public sealed class SettingsEndpointTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon =
        new(year: 2026, month: 12, day: 28, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);

    private PanelFixture _panel = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _panel = await PanelFixture.StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        if (_panel is not null)
        {
            await _panel.DisposeAsync();
        }
    }

    [Fact]
    public async Task Without_a_start_of_the_worker_no_role_is_shown()
    {
        var answer = await ReadAsync();

        Assert.False(answer.Recorded);
        Assert.Empty(answer.Roles);
        Assert.Equal(["claude-fable-5-2", "claude-opus-5-6", "claude-sonnet-5-6", "claude-haiku-5-5"], answer.Models);
        Assert.Equal(["low", "medium", "high", "xhigh", "max"], answer.Efforts);
    }

    [Fact]
    public async Task The_answer_shows_the_file_until_a_row_exists()
    {
        await RecordDefaultsAsync();

        var answer = await ReadAsync();

        Assert.True(answer.Recorded);
        AgentRole[] order = [AgentRole.Writer, AgentRole.Reviewer, AgentRole.Planner, AgentRole.Sweep, AgentRole.Triage];
        Assert.Equal(order.Select(FromFile), answer.Roles);
    }

    [Fact]
    public async Task The_answer_shows_the_newest_row_of_a_role()
    {
        await RecordDefaultsAsync();
        var first = DefaultOf(AgentRole.Planner) with { Model = "claude-opus-5-6", Effort = "low" };
        var second = new RoleValues(
            Model: "claude-sonnet-5-6", Effort: "max", MaxTurns: 7, MaxBudgetUsd: 1.5m, TimeoutSeconds: 900);
        var firstId = await RecordRowAsync(AgentRole.Planner, first, Noon);
        var secondId = await RecordRowAsync(AgentRole.Planner, second, Noon.AddHours(1));

        var answer = await ReadAsync();

        var planner = FromFile(AgentRole.Planner) with
        {
            Model = second.Model,
            Effort = second.Effort,
            MaxTurns = second.MaxTurns,
            MaxBudgetUsd = second.MaxBudgetUsd,
            TimeoutSeconds = second.TimeoutSeconds,
            Basis = secondId,
            ChangedAt = Noon.AddHours(1),
        };
        Assert.Equal(planner, RoleOf(answer, AgentRole.Planner));
        Assert.Equal([Change(secondId, AgentRole.Planner, second, Noon.AddHours(1)),
            Change(firstId, AgentRole.Planner, first, Noon)], answer.Changes);
    }

    [Fact]
    public async Task A_row_that_breaks_the_rule_is_shown_as_not_used()
    {
        await RecordDefaultsAsync();
        var values = DefaultOf(AgentRole.Reviewer) with { Model = "made-up", MaxTurns = 3 };
        var id = await RecordRowAsync(AgentRole.Reviewer, values, Noon);

        var answer = await ReadAsync();

        var reviewer = FromFile(AgentRole.Reviewer) with
        {
            Basis = id,
            ChangedAt = Noon,
            Refusal = "The reviewer's model must be one of the offered models.",
        };
        Assert.Equal(reviewer, RoleOf(answer, AgentRole.Reviewer));
    }

    // Every role has numbers of its own, so an answer that mixes two roles up is not equal.
    private static RoleValues DefaultOf(AgentRole role) => new(
        Model: $"claude-file-{AgentRoleNames.Name(role)}",
        Effort: "high",
        MaxTurns: 40 + (int)role,
        MaxBudgetUsd: 2 + (int)role,
        TimeoutSeconds: 600 + (int)role);

    private static RoleSettingsDto FromFile(AgentRole role)
    {
        var values = DefaultOf(role);

        return new RoleSettingsDto(
            Role: AgentRoleNames.Name(role),
            Model: values.Model,
            Effort: values.Effort,
            MaxTurns: values.MaxTurns,
            MaxBudgetUsd: values.MaxBudgetUsd,
            TimeoutSeconds: values.TimeoutSeconds,
            Basis: null,
            ChangedAt: null,
            FileModel: values.Model,
            Refusal: null);
    }

    private static SettingsChangeDto Change(long id, AgentRole role, RoleValues values, DateTimeOffset changedAt) => new(
        Id: id,
        Role: AgentRoleNames.Name(role),
        Model: values.Model,
        Effort: values.Effort,
        MaxTurns: values.MaxTurns,
        MaxBudgetUsd: values.MaxBudgetUsd,
        TimeoutSeconds: values.TimeoutSeconds,
        ChangedAt: changedAt);

    private static RoleSettingsDto RoleOf(SettingsResponseDto answer, AgentRole role) =>
        Assert.Single(answer.Roles, line => line.Role == AgentRoleNames.Name(role));

    private async Task<SettingsResponseDto> ReadAsync() =>
        (await _panel.Client.GetFromJsonAsync<SettingsResponseDto>("/api/settings", Ct))!;

    private Task RecordDefaultsAsync()
    {
        var store = new PostgresRoleSettingsStore(_panel.Database.DataSource);

        return store.RecordDefaultsAsync(AgentRoles.All.ToDictionary(role => role, DefaultOf), Ct);
    }

    // Written with SQL, so a test can also store a row that the rule refuses, and can name its time.
    private async Task<long> RecordRowAsync(AgentRole role, RoleValues values, DateTimeOffset changedAt)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);

        return await connection.ExecuteScalarAsync<long>(
            """
            insert into role_settings (role, model, effort, max_turns, max_budget_usd, timeout_seconds, changed_at)
            values (@role, @model, @effort, @maxTurns, @maxBudgetUsd, @timeoutSeconds, @changedAt)
            returning id
            """,
            new
            {
                role = AgentRoleNames.Name(role),
                model = values.Model,
                effort = values.Effort,
                maxTurns = values.MaxTurns,
                maxBudgetUsd = values.MaxBudgetUsd,
                timeoutSeconds = values.TimeoutSeconds,
                changedAt,
            });
    }
}
