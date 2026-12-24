using Cade.Adapters.Postgres.Panel;
using Cade.Adapters.Postgres.Runs;
using Cade.Application.Panel;
using Cade.Domain.Planning;
using Cade.Domain.Tasks;
using Cade.Tests.Support;
using Dapper;

namespace Cade.Tests.Adapters.Postgres;

public sealed class PostgresPanelQueriesTests : IAsyncLifetime
{
    private PostgresTestDatabase _database = null!;
    private PostgresPanelQueries _queries = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queries = new PostgresPanelQueries(_database.DataSource, new PostgresRunEvidenceStore(_database.DataSource));
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Category", "Postgres")]
    public async Task Everything_that_waits_is_listed_once()
    {
        // The hours since each thing waits differ from the order in which the things are written.
        await TaskAsync("held", "awaiting_decision", hours: 1);
        var split = await TaskAsync("split", "awaiting_decision", hours: 5);
        await TaskAsync("question", "awaiting_answer", hours: 2);
        var merge = await TaskAsync("merge", "delivered", hours: 6, mergeState: "open");
        await TaskAsync("failure", "needs_human", hours: 4);
        await FindingAsync(hours: 3);

        foreach (var state in new[] { "queued", "running", "verifying", "reviewing", "fixing", "gated", "delivering", "closed" })
        {
            await TaskAsync("other-" + state, state, hours: 7);
        }

        await TaskAsync("merged", "delivered", hours: 8, mergeState: "merged");
        var closed = await TaskAsync("closed-split", "closed", hours: 9);
        await SplitDecisionAsync(split, await RunAsync("split-20261224101500-plan-1", split, "plan"));
        await SplitDecisionAsync(closed, await RunAsync("closed-split-20261224101500-plan-1", closed, "plan"));
        await Execute(
            """
            insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at)
            values (@merge, 'merge', 'code', 'merge_as_is', @run, now())
            """,
            new { merge, run = await RunAsync("merge-20261224101500-review-1", merge, "review") });

        var waiting = await _queries.ListWaitingAsync(Ct);

        Assert.Equal(
            ["merge merge", "split split", "failure failure", "finding", "question question", "held held"],
            waiting.Select(Described));
    }

    private static string Described(WaitingItem item) => item switch
    {
        WaitingItem.Question question => $"question {question.Task.Id}",
        WaitingItem.Failure failure => $"failure {failure.Task.Id}",
        WaitingItem.Merge merge => $"merge {merge.Task.Id}",
        WaitingItem.Split split => $"split {split.Task.Id}",
        WaitingItem.HeldChange held => $"held {held.Task.Id}",
        WaitingItem.Finding => "finding",
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Unknown waiting item."),
    };

    private async Task<long> TaskAsync(string slug, string state, int hours, string? mergeState = null) => await Scalar<long>(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt, state_since,
            pull_request_number, pull_request_url, merge_state)
        values ('file', @slug, @slug, 'chore', 'test/sample', 'main', @slug, 'spec', @state, 1,
            now() - make_interval(hours => @hours), @number, @url, @mergeState)
        returning id
        """,
        new
        {
            slug,
            state,
            hours,
            mergeState,
            number = mergeState is null ? (int?)null : 1,
            url = mergeState is null ? null : "https://example.invalid/pr/1",
        });

    private async Task<string> RunAsync(string id, long task, string kind)
    {
        await Execute(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            values (@id, @task, 1, @kind, 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0, now(), 1,
                'no_changes', '/records/a')
            """,
            new { id, task, kind });
        return id;
    }

    private Task SplitDecisionAsync(long task, string planRun)
    {
        SplitChild[] children = [Child("Add the first part"), Child("Add the second part")];
        Assert.True(SplitProposal.TryCreate(children, out var proposal, out _));
        return Execute(
            """
            insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at, payload)
            values (@task, 'approve_split', 'split', 'split', @planRun, now(), @payload::jsonb)
            """,
            new { task, planRun, payload = RunEvidenceCodec.Serialize(proposal) });
    }

    private static SplitChild Child(string title) => new(
        new IssueBody(
            Title: TaskTitle.Parse(title), Goal: "Do it.", AcceptanceCriteria: "- It is done.", Kind: TaskKind.Chore,
            Area: null, OutOfScope: null),
        DependsOn: []);

    private async Task FindingAsync(int hours)
    {
        var job = await Scalar<long>(
            """
            insert into jobs (kind, repo, night, window_start, window_end)
            values ('night', 'test/sample', '2026-12-24', now(), now())
            returning id
            """);
        await Execute(
            """
            insert into runs (id, job_id, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty, agent_cli,
                agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            values ('night-20261224010000-sweep-1', @job, 'sweep', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image',
                'runc', 0, now(), 1, 'swept', '/records/b')
            """,
            new { job });
        var finding = await Scalar<long>(
            """
            insert into findings (source, run_id, job_id, repo, text, verdict, verdict_reason, triaged_at)
            values ('sweep', 'night-20261224010000-sweep-1', @job, 'test/sample', 'A problem', 'file', 'It is real', now())
            returning id
            """,
            new { job });
        await Execute(
            """
            insert into decisions (finding_id, action, category, proposal, proposed_at)
            values (@finding, 'file_finding', 'finding', 'file', now() - make_interval(hours => @hours))
            """,
            new { finding, hours });
    }

    private async Task<T> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(sql, parameters);
    }

    private async Task Execute(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
