using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cade.Adapters.Postgres.Outbox.Results;
using Cade.Adapters.Postgres.Panel.Statistics;
using Cade.Adapters.Postgres.Telemetry;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories.PullRequests;
using Cade.Panel.Api.Statistics;
using Dapper;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Panel.Api.Statistics;

[Trait("Category", "Postgres")]
public sealed class StatisticsAnswerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Midnight = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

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
    public async Task The_sums_are_what_the_rows_say()
    {
        var task = await TaskAsync("one", createdAt: At(8));
        await RunAsync(task, "before-writer", kind: "implement", startedAt: At(-14), seconds: 100, cost: 1.00m);
        await RunAsync(
            task, "before-reviewer", kind: "review", startedAt: At(-13), seconds: 40, cost: 0.20m, outcome: "reviewed");
        await RunAsync(
            task, "asked", kind: "implement", startedAt: At(9), seconds: 300, cost: 2.00m,
            result: """
            {"question": "What now?", "askedAt": "2026-12-10T10:10:00+01:00",
             "verification": {"passed": false}, "verifiedAt": "2026-12-10T09:20:00+00:00"}
            """);
        await RunAsync(task, "failed", kind: "implement", startedAt: At(10), seconds: 60, cost: 0.50m, outcome: "agent_failed");
        await RunAsync(task, "reviewer", kind: "review", startedAt: At(11), seconds: 20, cost: 0.25m, outcome: "reviewed");
        await OpenedAsync(task, number: 7, at: At(9));
        await AnswerAsync(task, at: At(9, 40));
        await MergeAsync(task, proposedAt: At(9), decidedAt: At(11, 30));
        var older = await TaskAsync("older", createdAt: At(-500));
        await OpenedAsync(older, number: 8, at: At(-499));
        await MergeAsync(older, proposedAt: At(-499), decidedAt: At(-498));
        await StoreStagesAsync(Stage("verifying", seconds: 30), Stage("running", seconds: 90));

        var answer = await ReadAsync("week", zone: "UTC");

        var totals = new TotalsDto(
            CostUsd: 3.95m, Runs: 5, WentWrong: 1, PullRequests: 1, ToPullRequestMs: 3_600_000, AnswerWaitMs: 1_800_000,
            DecisionWaitMs: 9_000_000);
        Assert.Equal("week", answer.Period);
        Assert.Equal(totals, answer.Totals);

        var dayBefore = new SlotDto(From: At(-24), CostUsd: 1.20m, WentWell: 2, WentWrong: 0);
        var day = new SlotDto(From: Midnight, CostUsd: 2.75m, WentWell: 2, WentWrong: 1);
        Assert.Equal(7, answer.Slots.Count);
        Assert.Equal(Midnight.AddDays(-6), answer.Slots[0].From);
        Assert.Equal([dayBefore, day], answer.Slots.Where(slot => slot != new SlotDto(slot.From, 0, 0, 0)));

        var writer = new RoleSumDto(Role: "writer", Runs: 3, WentWrong: 1, MedianMs: 100_000, CostUsd: 3.50m);
        var reviewer = new RoleSumDto(Role: "reviewer", Runs: 2, WentWrong: 0, MedianMs: 30_000, CostUsd: 0.45m);
        var checks = new RoleSumDto(Role: "checks", Runs: 1, WentWrong: 1, MedianMs: 30_000, CostUsd: 0);
        Assert.Equal([writer, reviewer, checks], answer.Roles);

        var running = new StageSumDto(State: "running", Times: 1, MedianMs: 90_000, TotalMs: 90_000);
        var verifying = new StageSumDto(State: "verifying", Times: 1, MedianMs: 30_000, TotalMs: 30_000);
        Assert.Equal([running, verifying], answer.Stages);

        var earlier = new DecidedPullRequestDto(Number: 8, Decision: "as-is");
        var later = new DecidedPullRequestDto(Number: 7, Decision: "as-is");
        Assert.Equal([earlier, later], answer.PullRequests);
    }

    [Fact]
    public async Task A_day_ends_at_midnight_of_the_zone()
    {
        var task = await TaskAsync("late", createdAt: At(-2));
        await RunAsync(task, "late", kind: "implement", startedAt: At(0, -30), seconds: 60, cost: 1.00m);

        var utc = await ReadAsync("today", zone: "UTC");
        var warsaw = await ReadAsync("today", zone: "Europe/Warsaw");

        Assert.Equal(Midnight, utc.Slots[0].From);
        Assert.Equal((0, 1), (utc.Totals.Runs, utc.Before.Runs));
        Assert.Equal(new SlotDto(From: At(-1), CostUsd: 1.00m, WentWell: 1, WentWrong: 0), warsaw.Slots[0]);
        Assert.Equal((1, 0), (warsaw.Totals.Runs, warsaw.Before.Runs));
        Assert.Equal(24, warsaw.Slots.Count);
    }

    [Fact]
    public async Task An_unknown_zone_counts_in_utc()
    {
        var task = await TaskAsync("late", createdAt: At(-2));
        await RunAsync(task, "late", kind: "implement", startedAt: At(0, -30), seconds: 60, cost: 1.00m);
        await RunAsync(task, "morning", kind: "implement", startedAt: At(10), seconds: 60, cost: 2.00m);

        var utc = await ReadAsync("today", zone: "UTC");
        var unknown = await ReadAsync("today", zone: "Nowhere/City");

        Assert.Equal(utc.Slots, unknown.Slots);
        Assert.Equal(utc.Totals, unknown.Totals);
        Assert.Equal(1, unknown.Totals.Runs);
    }

    [Fact]
    public async Task The_route_answers_a_period_and_knows_no_other()
    {
        await using var panel = await PanelFixture.StartAsync(Ct);

        var week = await panel.Client.GetFromJsonAsync<JsonElement>("/api/statistics/week", Ct);
        using var year = await panel.Client.GetAsync(new Uri("/api/statistics/year", UriKind.Relative), Ct);

        Assert.Equal(0, week.GetProperty("totals").GetProperty("runs").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, year.StatusCode);
    }

    private static DateTimeOffset At(int hour, int minute = 0) => Midnight.AddHours(hour).AddMinutes(minute);

    private static SpanRecord Stage(string state, int seconds) => new(
        TraceId: "trace", SpanId: state, ParentSpanId: null, Name: $"stage {state}", StartedAt: At(9),
        Duration: TimeSpan.FromSeconds(seconds), Failed: false,
        Texts: new Dictionary<string, string> { ["cade.task.state"] = state },
        Numbers: new Dictionary<string, double>(), Marks: []);

    private async Task<StatisticsResponseDto> ReadAsync(string period, string zone)
    {
        var queries = new PostgresStatisticsQueries(_database.DataSource);
        var result = await StatisticsEndpoints.StatisticsAsync(period, zone, queries, new FixedClock(Noon), Ct);
        return Assert.IsType<Ok<StatisticsResponseDto>>(result).Value!;
    }

    private Task StoreStagesAsync(params SpanRecord[] stages)
    {
        var options = Options.Create(new SpanStoreOptions());
        return new PostgresSpanStore(_database.DataSource, options, new FixedClock(Noon)).StoreAsync(stages, Ct);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<long> TaskAsync(string slug, DateTimeOffset createdAt)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<long>(
            """
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, created_at)
            values ('file', @slug, @slug, 'chore', 'test/sample', 'main', @slug, 'spec', @createdAt)
            returning id
            """,
            new { slug, createdAt });
    }

    private Task RunAsync(
        long task, string id, string kind, DateTimeOffset startedAt, int seconds, decimal cost, string outcome = "committed",
        string? result = null) => ExecuteAsync(
        """
        insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
            agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome,
            total_cost_usd, record_path, result)
        values (@id, @task, 1, @kind, 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0, @startedAt,
            @durationMs, @outcome, @cost, '/records/a', @result::jsonb)
        """,
        new { id, task, kind, startedAt, durationMs = seconds * 1000L, outcome, cost, result });

    private Task OpenedAsync(long task, int number, DateTimeOffset at)
    {
        var pullRequest = new PullRequestRef(number, new Uri("https://example.invalid/pr"));
        var result = OutboxResultCodec.ResultJson(pullRequest, commentId: null, issue: null);
        return ExecuteAsync(
            """
            insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload, status, result, updated_at)
            values (@task, 1, 1, 'open_pull_request', @key, '{}', 'done', @result::jsonb, @at)
            """,
            new { task, key = $"open-{number}", result, at });
    }

    private Task AnswerAsync(long task, DateTimeOffset at) => ExecuteAsync(
        """
        insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at)
        values (1, @task, 1, 'answer', 'Yes.', @at)
        """,
        new { task, at });

    private Task MergeAsync(long task, DateTimeOffset proposedAt, DateTimeOffset decidedAt) => ExecuteAsync(
        """
        insert into decisions (task_id, action, category, proposal, proposed_at, decision, decided_at)
        values (@task, 'merge', 'code', 'merge_as_is', @proposedAt, 'merged_as_is', @decidedAt)
        """,
        new { task, proposedAt, decidedAt });
}
