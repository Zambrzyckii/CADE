using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    [Fact]
    public async Task A_save_stores_one_row_for_each_changed_role()
    {
        await RecordDefaultsAsync();
        var writer = DefaultOf(AgentRole.Writer) with { MaxBudgetUsd = 7.5m };
        var sweep = DefaultOf(AgentRole.Sweep);

        using var response = await PostAsync(BodyOf(ChangeOf(AgentRole.Writer, writer), ChangeOf(AgentRole.Sweep, sweep)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([("writer", writer.Model, writer.MaxBudgetUsd)], await RowsAsync());
        var answer = await ReadAsync();
        var shown = RoleOf(answer, AgentRole.Writer);
        Assert.Equal(writer.MaxBudgetUsd, shown.MaxBudgetUsd);
        Assert.Equal(Assert.Single(answer.Changes).Id, shown.Basis);
    }

    [Fact]
    public async Task A_save_from_an_old_page_is_refused()
    {
        await RecordDefaultsAsync();
        var stored = DefaultOf(AgentRole.Writer) with { MaxBudgetUsd = 4 };
        await RecordRowAsync(AgentRole.Writer, stored, Noon);
        var old = ChangeOf(AgentRole.Writer, stored with { MaxBudgetUsd = 5 });

        using var response = await PostAsync(BodyOf(old));

        await AssertRefusedAsync(
            response, HttpStatusCode.Conflict,
            "The writer's settings changed after this page read them. Check them and save again.");
        Assert.Equal([("writer", stored.Model, stored.MaxBudgetUsd)], await RowsAsync());
    }

    [Fact]
    public async Task The_same_save_sent_twice_stores_one_row()
    {
        await RecordDefaultsAsync();
        var writer = DefaultOf(AgentRole.Writer) with { MaxBudgetUsd = 7.5m };
        var body = BodyOf(ChangeOf(AgentRole.Writer, writer));

        using var first = await PostAsync(body);
        using var second = await PostAsync(body);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        Assert.Equal([("writer", writer.Model, writer.MaxBudgetUsd)], await RowsAsync());
    }

    [Fact]
    public async Task The_model_of_the_file_is_taken_though_no_list_offers_it()
    {
        var file = DefaultOf(AgentRole.Writer) with { Model = "claude-custom-1" };
        await RecordDefaultsAsync(writer: file);
        var writer = file with { MaxBudgetUsd = 7.5m };

        using var response = await PostAsync(BodyOf(ChangeOf(AgentRole.Writer, writer)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([("writer", writer.Model, writer.MaxBudgetUsd)], await RowsAsync());
    }

    [Fact]
    public async Task A_save_replaces_a_row_that_is_not_used()
    {
        await RecordDefaultsAsync();
        var file = DefaultOf(AgentRole.Writer);
        var unused = file with { Model = "made-up" };
        var basis = await RecordRowAsync(AgentRole.Writer, unused, Noon);

        using var response = await PostAsync(BodyOf(ChangeOf(AgentRole.Writer, file, basis)));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(
            [("writer", unused.Model, unused.MaxBudgetUsd), ("writer", file.Model, file.MaxBudgetUsd)], await RowsAsync());
        Assert.Null(RoleOf(await ReadAsync(), AgentRole.Writer).Refusal);
    }

    [Theory]
    [InlineData("maxBudgetUsd", "0", "The writer's budget in USD must be above 0.")]
    [InlineData("maxBudgetUsd", "1000.5", "The writer's budget in USD must be at most 1000.")]
    [InlineData("model", "\"made-up\"", "The writer's model must be one of the offered models.")]
    [InlineData("effort", "\"extreme\"", "The writer's effort must be one of low, medium, high, xhigh, max.")]
    [InlineData("maxTurns", "1.5", "The writer's number of turns must be a whole number of at most 2147483647.")]
    [InlineData("timeoutSeconds", "0", "The writer's time limit in seconds must be at least 1.")]
    [InlineData("timeoutSeconds", "86401", "The writer's time limit in seconds must be at most 86400.")]
    [InlineData("maxBudgetUsd", "null", "The writer's budget in USD is missing.")]
    public async Task A_refused_value_stores_nothing(string member, string value, string sentence)
    {
        await RecordDefaultsAsync();
        var reviewer = ChangeOf(AgentRole.Reviewer, DefaultOf(AgentRole.Reviewer) with { MaxBudgetUsd = 9 });
        var writer = ChangeOf(AgentRole.Writer, DefaultOf(AgentRole.Writer));
        writer[member] = JsonNode.Parse(value);

        using var response = await PostAsync(BodyOf(reviewer, writer));

        await AssertRefusedAsync(response, HttpStatusCode.BadRequest, sentence);
        Assert.Empty(await RowsAsync());
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{ "roles": [] }""")]
    [InlineData("""{ "roles": [{ "role": "checks" }] }""")]
    [InlineData("""{ "roles": [{ "role": "writer" }, { "role": "writer" }] }""")]
    public async Task A_body_that_no_page_sends_is_refused(string body)
    {
        await RecordDefaultsAsync();

        using var response = await PostAsync(body);

        await AssertRefusedAsync(response, HttpStatusCode.BadRequest, "This request did not come from a page of the panel.");
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task A_save_before_the_worker_recorded_its_values_is_refused()
    {
        var writer = ChangeOf(AgentRole.Writer, DefaultOf(AgentRole.Writer) with { MaxBudgetUsd = 7.5m });

        using var response = await PostAsync(BodyOf(writer));

        await AssertRefusedAsync(
            response, HttpStatusCode.Conflict,
            "The worker has not recorded its settings yet. Start the worker once, then save again.");
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task The_origin_rule_holds_for_the_settings_route()
    {
        await RecordDefaultsAsync();
        var first = DefaultOf(AgentRole.Writer) with { MaxBudgetUsd = 7.5m };

        using var taken = await PostAsync(BodyOf(ChangeOf(AgentRole.Writer, first)));

        Assert.Equal(HttpStatusCode.NoContent, taken.StatusCode);
        var stored = ("writer", first.Model, first.MaxBudgetUsd);
        Assert.Equal([stored], await RowsAsync());

        var basis = RoleOf(await ReadAsync(), AgentRole.Writer).Basis;
        var second = ChangeOf(AgentRole.Writer, first with { MaxBudgetUsd = 8 }, basis);

        using var refused = await PostAsync(BodyOf(second), origin: "http://example.test");

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal([stored], await RowsAsync());
    }

    [Fact]
    public async Task A_raised_time_limit_keeps_a_night_from_reading_as_interrupted()
    {
        await RecordDefaultsAsync();
        await RecordNightAsync(windowEnd: DateTimeOffset.UtcNow.AddHours(-1));

        var before = await IsNightInterruptedAsync();
        var sweep = DefaultOf(AgentRole.Sweep) with { TimeoutSeconds = 7200 };
        await RecordRowAsync(AgentRole.Sweep, sweep, Noon);
        var after = await IsNightInterruptedAsync();

        Assert.True(before);
        Assert.False(after);
        const string run = "sample-20261228120000";
        var task = await RecordTaskWithRunAsync(run);
        foreach (var route in (string[])["/api/now", "/api/agents", $"/api/tasks/{task}", $"/api/runs/{run}"])
        {
            using var response = await _panel.Client.GetAsync(route, Ct);
            Assert.Equal((route, HttpStatusCode.OK), (route, response.StatusCode));
        }
    }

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

    private static JsonObject ChangeOf(AgentRole role, RoleValues values, long? basis = null) => new()
    {
        ["role"] = AgentRoleNames.Name(role),
        ["basis"] = basis,
        ["model"] = values.Model,
        ["effort"] = values.Effort,
        ["maxTurns"] = values.MaxTurns,
        ["maxBudgetUsd"] = values.MaxBudgetUsd,
        ["timeoutSeconds"] = values.TimeoutSeconds,
    };

    private static string BodyOf(params JsonNode[] changes) =>
        new JsonObject { ["roles"] = new JsonArray(changes) }.ToJsonString();

    private static async Task AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, string error)
    {
        Assert.Equal(status, response.StatusCode);
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(error, answer.GetProperty("error").GetString());
    }

    private async Task<HttpResponseMessage> PostAsync(string body, string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/settings")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Origin", origin ?? _panel.Client.BaseAddress!.GetLeftPart(UriPartial.Authority));

        return await _panel.Client.SendAsync(request, Ct);
    }

    private async Task<IReadOnlyList<(string Role, string Model, decimal Budget)>> RowsAsync()
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        var rows = await connection.QueryAsync<(string Role, string Model, decimal Budget)>(
            "select role, model, max_budget_usd from role_settings order by id");

        return [.. rows];
    }

    private async Task<SettingsResponseDto> ReadAsync() =>
        (await _panel.Client.GetFromJsonAsync<SettingsResponseDto>("/api/settings", Ct))!;

    private async Task<bool> IsNightInterruptedAsync()
    {
        var answer = await _panel.Client.GetFromJsonAsync<JsonElement>("/api/nights", Ct);
        var night = Assert.Single(answer.GetProperty("nights").EnumerateArray());

        return night.GetProperty("line").GetProperty("interrupted").GetBoolean();
    }

    private async Task RecordNightAsync(DateTimeOffset windowEnd)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            """
            insert into jobs (kind, repo, night, window_start, window_end)
            values ('night', 'test/sample', '2026-12-28', @windowStart, @windowEnd)
            """,
            new { windowStart = windowEnd.AddHours(-1).UtcDateTime, windowEnd = windowEnd.UtcDateTime });
    }

    private async Task<long> RecordTaskWithRunAsync(string run)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);

        return await connection.ExecuteScalarAsync<long>(
            """
            with task as (
                insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt)
                values ('file', 'sample', 'sample', 'chore', 'test/sample', 'main', 'sample', 'spec', 'gated', 1)
                returning id
            )
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            select @run, id, 1, 'implement', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0,
                now(), 1, 'no_changes', '/records/a'
            from task
            returning task_id
            """,
            new { run });
    }

    private Task RecordDefaultsAsync(RoleValues? writer = null)
    {
        var store = new PostgresRoleSettingsStore(_panel.Database.DataSource);
        var defaults = AgentRoles.All.ToDictionary(role => role, DefaultOf);
        defaults[AgentRole.Writer] = writer ?? defaults[AgentRole.Writer];

        return store.RecordDefaultsAsync(defaults, Ct);
    }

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
