using System.Net.Http.Json;
using System.Text.Json;
using Cade.Adapters.Postgres.Telemetry;
using Cade.Application.Telemetry;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Timelines;
using Dapper;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Panel.Api.Timelines;

[Trait("Category", "Postgres")]
public sealed class TimelineAnswerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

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
    public async Task An_attempt_shows_its_stages_runs_steps_and_deliveries()
    {
        const string run = "one-20261210120000";
        var task = await TaskAsync(slug: "one", state: "closed", stateSince: Noon);
        await RunAsync(run, task, attempt: 1);
        SpanMark[] marks =
        [
            new("environment-ready", Noon.AddMilliseconds(5000)),
            new("first-output", Noon.AddMilliseconds(7500)),
        ];
        await StoreAsync(
            Attempt(trace: "t", id: "a", startMs: -1000, task: "one", number: 1),
            Span(
                trace: "t", id: "delivery", name: "delivery open_pull_request", startMs: 70000, durationMs: 800,
                failed: true),
            Span(trace: "t", id: "verifying", name: "stage verifying", startMs: 61000, durationMs: 4000) with
            {
                Texts = new Dictionary<string, string> { ["cade.task.next_state"] = "fixing" },
            },
            Span(trace: "t", id: "scan", name: "step ScanCommitStep", startMs: 43000, durationMs: 500, parent: "run") with
            {
                Texts = new Dictionary<string, string> { ["cade.run.outcome"] = "secret_detected" },
            },
            Span(trace: "t", id: "agent", name: "step RunAgentStep", startMs: 2000, durationMs: 40000, parent: "run") with
            {
                Marks = marks,
            },
            Run(trace: "t", id: "run", kind: "implement", run: run, startMs: 1000, durationMs: 50000, parent: "running"),
            Span(trace: "t", id: "running", name: "stage running", startMs: 0, durationMs: 60000));

        var timeline = Assert.Single(await TimelinesAsync(task));

        var bars = BarsOf(timeline);
        Assert.Equal(
            [
                "stage running 0 60000 -",
                "run implement 1000 50000 writer",
                "step RunAgentStep 2000 40000 writer",
                "step ScanCommitStep 43000 500 writer",
                "stage verifying 61000 4000 checks",
                "delivery open_pull_request 70000 800 -",
            ],
            bars.Select(Described));
        Assert.Equal(Noon, timeline.GetProperty("startedAt").GetDateTimeOffset());
        Assert.Equal(70800, timeline.GetProperty("durationMs").GetInt64());
        Assert.Equal([null, run, null, null, null, null], bars.Select(bar => bar.GetProperty("run").GetString()));
        Assert.Equal([false, false, false, true, true, true], bars.Select(bar => bar.GetProperty("failed").GetBoolean()));
        Assert.Equal([null, null, 3000L, null, null, null], bars.Select(bar => NumberOf(bar, "readyMs")));
        Assert.Equal([null, null, 5500L, null, null, null], bars.Select(bar => NumberOf(bar, "firstOutputMs")));
        Assert.DoesNotContain(bars, bar => bar.GetProperty("open").GetBoolean());
    }

    [Fact]
    public async Task A_running_attempt_shows_its_finished_stages_and_the_open_one()
    {
        const string run = "one-20261210120000";
        var now = DateTimeOffset.UtcNow;
        var start = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero).AddMinutes(-10);
        var task = await TaskAsync(slug: "one", state: "reviewing", stateSince: start.AddMinutes(5), leased: true);
        await RunAsync(run, task, attempt: 1);
        await StoreAsync(
            Span(trace: "t", id: "running", name: "stage running", startMs: 0, durationMs: 100000, since: start),
            Run(
                trace: "t", id: "run", kind: "implement", run: run, startMs: 1000, durationMs: 90000, parent: "running",
                since: start),
            Span(trace: "t", id: "verifying", name: "stage verifying", startMs: 100000, durationMs: 5000, since: start) with
            {
                Texts = new Dictionary<string, string> { ["cade.task.next_state"] = "reviewing" },
            });

        var first = BarsOf(Assert.Single(await TimelinesAsync(task)));
        await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        var second = BarsOf(Assert.Single(await TimelinesAsync(task)));

        Assert.Equal(
            ["stage running 0 100000 -", "run implement 1000 90000 writer", "stage verifying 100000 5000 checks"],
            first.Take(3).Select(Described));
        Assert.Equal([false, false, false, true], first.Select(bar => bar.GetProperty("open").GetBoolean()));
        Assert.DoesNotContain(first, bar => bar.GetProperty("failed").GetBoolean());
        var open = first[3];
        Assert.Equal("reviewing", open.GetProperty("word").GetString());
        Assert.Equal("stage", open.GetProperty("lane").GetString());
        Assert.Equal(300000, open.GetProperty("startMs").GetInt64());
        Assert.True(second[3].GetProperty("durationMs").GetInt64() > open.GetProperty("durationMs").GetInt64());

        var work = new OpenWork(Lane: "stage", Word: "reviewing", Since: start.AddMinutes(5), LiveRuns: [LiveLine(run, start)]);
        var span = Run(
            trace: "t", id: "run", kind: "implement", run: run, startMs: 1000, durationMs: 90000, parent: "running",
            since: start);

        var live = Assert.Single(RunBarsOf(TimelineBars.Of([], work, now)));
        var stored = Assert.Single(RunBarsOf(TimelineBars.Of([span], work, now)));

        Assert.Equal((run, true), (live.Run, live.Open));
        Assert.Equal((run, false), (stored.Run, stored.Open));
    }

    [Fact]
    public async Task An_attempt_without_spans_has_no_timeline()
    {
        var older = await TaskAsync(slug: "older", state: "closed", stateSince: Noon);
        await RunAsync("older-20261209120000", older, attempt: 1);
        var newest = await TaskAsync(slug: "newest", state: "closed", stateSince: Noon, attempt: 2);
        await RunAsync("newest-20261209120000", newest, attempt: 1);
        await RunAsync("newest-20261210120000", newest, attempt: 2);
        await StoreAsync(
            Attempt(trace: "t", id: "a", startMs: 0, task: "newest", number: 2),
            Span(trace: "t", id: "running", name: "stage running", startMs: 0, durationMs: 1000));

        var ofOlder = Assert.Single(await TimelinesAsync(older));
        var ofNewest = await TimelinesAsync(newest);

        Assert.Equal(JsonValueKind.Null, ofOlder.ValueKind);
        Assert.Equal([JsonValueKind.Object, JsonValueKind.Null], ofNewest.Select(timeline => timeline.ValueKind));
        Assert.Equal(["stage running 0 1000 -"], BarsOf(ofNewest[0]).Select(Described));
    }

    [Fact]
    public async Task A_trace_without_its_attempt_span_is_found_through_its_run()
    {
        const string run = "one-20261210120000";
        var task = await TaskAsync(slug: "one", state: "needs_human", stateSince: Noon);
        await RunAsync(run, task, attempt: 1);
        await StoreAsync(
            Span(trace: "t", id: "running", name: "stage running", startMs: 0, durationMs: 9000),
            Run(trace: "t", id: "run", kind: "implement", run: run, startMs: 100, durationMs: 4000, parent: "running"),
            Span(
                trace: "t", id: "lost", name: "step CreateWorkspaceStep", startMs: 5000, durationMs: 100,
                parent: "never-stored"),
            Span(trace: "t", id: "newer", name: "run audit", startMs: 6000, durationMs: 100, parent: "running"),
            Span(trace: "t", id: "unknown", name: "pause running", startMs: 7000, durationMs: 100, parent: "running"),
            Span(trace: "other", id: "stage", name: "stage running", startMs: 0, durationMs: 9000));

        var timeline = Assert.Single(await TimelinesAsync(task));

        Assert.Equal(
            [
                "stage running 0 9000 -",
                "run implement 100 4000 writer",
                "step CreateWorkspaceStep 5000 100 -",
                "run audit 6000 100 -",
            ],
            BarsOf(timeline).Select(Described));
    }

    [Fact]
    public async Task A_night_is_found_whatever_the_case_of_its_repository()
    {
        await ExecuteAsync(
            """
            insert into jobs (kind, repo, night, window_start, window_end, outcome, finished_at)
            values ('night', 'test/sample', '2026-12-09', @start, @start, 'done', @start)
            """,
            new { start = Noon.UtcDateTime });
        await StoreAsync(
            Night(trace: "first", id: "night", night: "2026-12-09", repository: "Test/Sample", durationMs: 1500),
            Night(trace: "second", id: "other-repository", night: "2026-12-09", repository: "test/other", durationMs: 9000),
            Night(trace: "third", id: "other-night", night: "2026-12-08", repository: "test/sample", durationMs: 9000));

        var answer = await _panel.Client.GetFromJsonAsync<JsonElement>("/api/nights", Ct);

        var night = Assert.Single(answer.GetProperty("nights").EnumerateArray());
        Assert.Equal(["night night 0 1500 -"], BarsOf(night.GetProperty("timeline")).Select(Described));
    }

    private static SpanRecord Span(
        string trace, string id, string name, int startMs, int durationMs, string? parent = null, bool failed = false,
        DateTimeOffset? since = null) => new(
        TraceId: trace, SpanId: id, ParentSpanId: parent, Name: name, StartedAt: (since ?? Noon).AddMilliseconds(startMs),
        Duration: TimeSpan.FromMilliseconds(durationMs), Failed: failed, Texts: new Dictionary<string, string>(),
        Numbers: new Dictionary<string, double>(), Marks: []);

    private static SpanRecord Run(
        string trace, string id, string kind, string run, int startMs, int durationMs, string parent,
        DateTimeOffset? since = null) =>
        Span(
            trace: trace, id: id, name: $"run {kind}", startMs: startMs, durationMs: durationMs, parent: parent,
            since: since) with
        {
            Texts = new Dictionary<string, string> { ["cade.run.id"] = run },
        };

    private static SpanRecord Attempt(string trace, string id, int startMs, string task, int number) =>
        Span(trace: trace, id: id, name: "attempt", startMs: startMs, durationMs: 100000) with
        {
            Texts = new Dictionary<string, string> { ["cade.task.id"] = task },
            Numbers = new Dictionary<string, double> { ["cade.task.attempt"] = number },
        };

    private static SpanRecord Night(string trace, string id, string night, string repository, int durationMs) =>
        Span(trace: trace, id: id, name: "night", startMs: 0, durationMs: durationMs) with
        {
            Texts = new Dictionary<string, string> { ["cade.night"] = night, ["cade.repository"] = repository },
        };

    private static RunLineDto LiveLine(string run, DateTimeOffset since) => new(
        Id: run, Role: "writer", Kind: "implement", Task: null, Job: null, Attempt: 1, Model: null, StartedAt: since,
        DurationMs: null, CostUsd: null, Turns: null, ToolCalls: null, Status: "live", Outcome: null, Verdict: null,
        WentWrong: false, Reason: null, Asked: false, ProposedSplit: false);

    private static IEnumerable<TimelineBarDto> RunBarsOf(TimelineDto? timeline) =>
        timeline!.Bars.Where(bar => bar.Lane == "run");

    private static JsonElement[] BarsOf(JsonElement timeline) => [.. timeline.GetProperty("bars").EnumerateArray()];

    private static string Described(JsonElement bar) => string.Join(
        ' ',
        bar.GetProperty("lane").GetString(),
        bar.GetProperty("word").GetString(),
        bar.GetProperty("startMs").GetInt64(),
        bar.GetProperty("durationMs").GetInt64(),
        bar.GetProperty("role").GetString() ?? "-");

    private static long? NumberOf(JsonElement bar, string name) =>
        bar.GetProperty(name) is { ValueKind: JsonValueKind.Number } number ? number.GetInt64() : null;

    private async Task<JsonElement[]> TimelinesAsync(long task)
    {
        var answer = await _panel.Client.GetFromJsonAsync<JsonElement>($"/api/tasks/{task}", Ct);
        return [.. answer.GetProperty("attempts").EnumerateArray().Select(attempt => attempt.GetProperty("timeline"))];
    }

    private Task StoreAsync(params SpanRecord[] spans) =>
        new PostgresSpanStore(_panel.Database.DataSource, Options.Create(new SpanStoreOptions()), TimeProvider.System)
            .StoreAsync(spans, Ct);

    private async Task<long> TaskAsync(
        string slug, string state, DateTimeOffset stateSince, int attempt = 1, bool leased = false)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<long>(
            """
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt, state_since,
                lease_owner, lease_expires_at)
            values ('file', @slug, @slug, 'chore', 'test/sample', 'main', @slug, 'spec', @state, @attempt, @since,
                case when @leased then 'worker' end, case when @leased then now() + interval '1 hour' end)
            returning id
            """,
            new { slug, state, attempt, since = stateSince.UtcDateTime, leased });
    }

    private Task RunAsync(string id, long task, int attempt) => ExecuteAsync(
        """
        insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
            agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
        values (@id, @task, @attempt, 'implement', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0,
            now(), 1, 'no_changes', '/records/a')
        """,
        new { id, task, attempt });

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
