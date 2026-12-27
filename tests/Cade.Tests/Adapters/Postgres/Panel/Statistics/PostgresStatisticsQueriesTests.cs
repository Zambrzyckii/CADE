using Cade.Adapters.Postgres.Outbox.Results;
using Cade.Adapters.Postgres.Panel.Statistics;
using Cade.Adapters.Postgres.Telemetry;
using Cade.Application.Panel.Statistics;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Dapper;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Postgres.Panel.Statistics;

[Trait("Category", "Postgres")]
public sealed class PostgresStatisticsQueriesTests : IAsyncLifetime
{
    private static readonly DateTimeOffset DayBefore = At(0).AddDays(-1);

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
    public async Task A_pull_request_counts_once_at_its_first_done_action()
    {
        var updated = await TaskAsync("updated");
        var waiting = await TaskAsync("waiting");
        await OpenActionAsync(updated, seq: 1, at: At(11), number: 7);
        await OpenActionAsync(updated, seq: 2, at: At(9), number: 7);
        await OpenActionAsync(updated, seq: 3, at: At(13), number: 7);
        await OpenActionAsync(waiting, seq: 1, at: At(10), number: 8, status: "pending");

        var opened = Assert.Single((await ReadAsync(DayBefore)).Opened);

        var task = new TaskKey(updated);
        var number = new PullRequestNumber(7);
        Assert.Equal(new OpenedPullRequest(Task: task, Number: number, OpenedAt: At(9), TaskCreatedAt: At(8)), opened);
        Assert.Empty((await ReadAsync(At(10))).Opened);
    }

    [Fact]
    public async Task An_answer_is_paired_with_the_question_of_its_attempt()
    {
        var task = await TaskAsync("asked");
        await QuestionAsync(task, attempt: 1, startedAt: At(9), askedAt: "2026-12-10T11:00:00+01:00");
        await AnswerAsync(task, attempt: 1, at: At(10, 30));
        await QuestionAsync(task, attempt: 2, startedAt: At(11), askedAt: "2026-12-10T13:00:00+01:00");
        await AnswerAsync(task, attempt: 2, at: At(12, 45));
        await QuestionAsync(task, attempt: 3, startedAt: At(13), askedAt: "2026-12-10T15:00:00+00:00");
        await AnswerAsync(task, attempt: 3, at: At(14));
        await QuestionAsync(task, attempt: 4, startedAt: At(16), askedAt: null);
        await AnswerAsync(task, attempt: 4, at: At(17));

        var waits = (await ReadAsync(DayBefore)).Answers.OrderBy(wait => wait.From).ToList();

        OwnerWait first = new(From: At(10), Until: At(10, 30));
        OwnerWait second = new(From: At(12), Until: At(12, 45));
        Assert.Equal([first, second], waits);
        Assert.All(waits, wait => Assert.Equal(TimeSpan.Zero, wait.From.Offset));
    }

    [Fact]
    public async Task Only_what_the_owner_decided_is_a_wait()
    {
        var merged = await TaskAsync("merged");
        var open = await TaskAsync("open");
        var split = await TaskAsync("split");
        await DecisionAsync(merged, "merge", proposedAt: At(9), decision: "merged_as_is", decidedAt: At(11));
        await DecisionAsync(open, "merge", proposedAt: At(9), decision: null, decidedAt: null);
        await DecisionAsync(split, "approve_split", proposedAt: At(10), decision: "approved", decidedAt: At(12));
        await FindingDecisionAsync(proposedAt: At(9), decidedAt: At(13));

        var waits = (await ReadAsync(DayBefore)).Decisions.OrderBy(wait => wait.Until);

        OwnerWait merge = new(From: At(9), Until: At(11));
        OwnerWait approval = new(From: At(10), Until: At(12));
        Assert.Equal([merge, approval], waits);
    }

    [Fact]
    public async Task A_decided_pull_request_keeps_its_own_number()
    {
        var task = await TaskAsync("restarted", pullRequest: 9);
        await OpenActionAsync(task, seq: 1, at: At(9), number: 7);
        await DecisionAsync(task, "merge", proposedAt: At(8), decision: "closed", decidedAt: At(10));
        await OpenActionAsync(task, seq: 2, at: At(11), number: 9);
        await DecisionAsync(task, "merge", proposedAt: At(10), decision: "merged_as_is", decidedAt: At(12));

        var decided = (await ReadAsync(At(0).AddDays(1))).Decided;

        Assert.Equal(
            [
                new DecidedPullRequest(new PullRequestNumber(9), MergeDecision.MergedAsIs, At(12)),
                new DecidedPullRequest(new PullRequestNumber(7), MergeDecision.Closed, At(10)),
            ],
            decided);
    }

    [Fact]
    public async Task A_stage_is_a_fact_and_an_attempt_is_not()
    {
        var store = new PostgresSpanStore(_database.DataSource, Options.Create(new SpanStoreOptions()), new FixedClock(At(12)));
        SpanRecord[] spans =
        [
            Span("attempt", name: "attempt", state: "delivering"),
            Span("stage", name: "stage verifying", state: "verifying"),
            Span("newer", name: "stage polishing", state: "polishing"),
        ];
        await store.StoreAsync(spans, Ct);

        var stage = Assert.Single((await ReadAsync(DayBefore)).Stages);

        Assert.Equal(new StageFact(TaskState.Verifying, At(9), TimeSpan.FromSeconds(90)), stage);
    }

    private static DateTimeOffset At(int hour, int minute = 0) => new(2026, 12, 10, hour, minute, 0, TimeSpan.Zero);

    private static SpanRecord Span(string id, string name, string state) => new(
        TraceId: "trace", SpanId: id, ParentSpanId: null, Name: name, StartedAt: At(9),
        Duration: TimeSpan.FromSeconds(90), Failed: false,
        Texts: new Dictionary<string, string> { ["cade.task.state"] = state },
        Numbers: new Dictionary<string, double>(), Marks: []);

    private Task<StatisticsFacts> ReadAsync(DateTimeOffset since) =>
        new PostgresStatisticsQueries(_database.DataSource).ReadAsync(since, Ct);

    private async Task<long> InsertAsync(string sql, object parameters)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<long>(sql, parameters);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }

    private Task<long> TaskAsync(string slug, int? pullRequest = null) => InsertAsync(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, created_at, pull_request_number,
            pull_request_url)
        values ('file', @slug, @slug, 'chore', 'test/sample', 'main', @slug, 'spec', @createdAt, @pullRequest, @url)
        returning id
        """,
        new { slug, createdAt = At(8), pullRequest, url = pullRequest is null ? null : "https://example.invalid/pr" });

    private Task OpenActionAsync(long task, int seq, DateTimeOffset at, int number, string status = "done")
    {
        var pullRequest = new PullRequestRef(number, new Uri("https://example.invalid/pr"));
        return ExecuteAsync(
            """
            insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload, status, result, updated_at)
            values (@task, 1, @seq, 'open_pull_request', @key, '{}', @status, @result::jsonb, @at)
            """,
            new
            {
                task,
                seq,
                key = $"{task}-{seq}",
                status,
                result = OutboxResultCodec.ResultJson(pullRequest, commentId: null, issue: null),
                at,
            });
    }

    private Task QuestionAsync(long task, int attempt, DateTimeOffset startedAt, string? askedAt) => ExecuteAsync(
        """
        insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
            agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
            result)
        values (@id, @task, @attempt, 'implement', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0,
            @startedAt, 1, 'no_changes', '/records/a',
            jsonb_strip_nulls(jsonb_build_object('question', 'What now?', 'askedAt', @askedAt::text)))
        """,
        new { id = $"asked-{attempt}", task, attempt, startedAt, askedAt });

    private Task AnswerAsync(long task, int attempt, DateTimeOffset at) => ExecuteAsync(
        """
        insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at)
        values (@attempt, @task, @attempt, 'answer', 'Yes.', @at)
        """,
        new { task, attempt, at });

    private Task DecisionAsync(
        long task, string action, DateTimeOffset proposedAt, string? decision, DateTimeOffset? decidedAt) => ExecuteAsync(
        """
        insert into decisions (task_id, action, category, proposal, proposed_at, decision, decided_at)
        values (@task, @action, 'code', case @action when 'merge' then 'merge_as_is' else 'split' end, @proposedAt,
            @decision, @decidedAt)
        """,
        new { task, action, proposedAt, decision, decidedAt });

    private async Task FindingDecisionAsync(DateTimeOffset proposedAt, DateTimeOffset decidedAt)
    {
        var job = await InsertAsync(
            """
            insert into jobs (kind, repo, night, window_start, window_end)
            values ('night', 'test/sample', '2026-12-09', @proposedAt, @proposedAt)
            returning id
            """,
            new { proposedAt });
        await ExecuteAsync(
            """
            insert into runs (id, job_id, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            values ('sweep', @job, 'sweep', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0,
                @proposedAt, 1, 'swept', '/records/a')
            """,
            new { job, proposedAt });
        var finding = await InsertAsync(
            """
            insert into findings (source, run_id, job_id, repo, text)
            values ('sweep', 'sweep', @job, 'test/sample', 'A finding.')
            returning id
            """,
            new { job });
        await ExecuteAsync(
            """
            insert into decisions (finding_id, action, category, proposal, proposed_at, decision, decided_at)
            values (@finding, 'file_finding', 'finding', 'file', @proposedAt, 'accepted', @decidedAt)
            """,
            new { finding, proposedAt, decidedAt });
    }
}
