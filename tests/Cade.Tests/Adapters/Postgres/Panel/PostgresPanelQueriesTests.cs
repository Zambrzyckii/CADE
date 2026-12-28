using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Panel;
using Cade.Adapters.Postgres.Runs;
using Cade.Adapters.Postgres.Runs.Evidence;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Panel;
using Cade.Domain.Planning;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Panel;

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

    /// <summary>
    /// The hours since each thing waits differ from the order in which the things are written.
    /// The second run of question belongs to the older attempt and is the newer run, so only its attempt keeps its question out.
    /// </summary>
    [Fact]
    [Trait("Category", "Postgres")]
    public async Task Everything_that_waits_is_listed_once()
    {
        var held = await TaskAsync("held", "awaiting_decision", hours: 1);
        var split = await TaskAsync("split", "awaiting_decision", hours: 5);
        var question = await TaskAsync("question", "awaiting_answer", hours: 2, attempt: 2);
        var merge = await TaskAsync("merge", "delivered", hours: 6, mergeState: "open");
        await TaskAsync("failure", "needs_human", hours: 4);
        var job = await SweepAsync();
        await FindingAsync(job, hours: 3);
        await FindingAsync(job, hours: 10, decision: "rejected");

        await RunAsync("question-20261224101500", question, "implement", attempt: 2, question: "What now?");
        await RunAsync("question-20261224101600", question, "implement", question: "What before?", hoursAgo: -1);

        foreach (var state in new[] { "queued", "running", "verifying", "reviewing", "fixing", "gated", "delivering", "closed" })
        {
            await TaskAsync("other-" + state, state, hours: 7);
        }

        await TaskAsync("merged", "delivered", hours: 8, mergeState: "merged");
        var closed = await TaskAsync("closed-split", "closed", hours: 9);
        await SplitDecisionAsync(split, await RunAsync("split-20261224101500-plan-1", split, "plan"));
        await SplitDecisionAsync(closed, await RunAsync("closed-split-20261224101500-plan-1", closed, "plan"));
        await MergeDecisionAsync(merge, await RunAsync("merge-20261224101500-review-1", merge, "review"));
        await MergeDecisionAsync(held, await RunAsync("held-20261224101500-review-1", held, "review"));

        var waiting = await _queries.ListWaitingAsync(Ct);

        Assert.Equal(
            ["merge merge", "split split", "failure failure", "finding", "question question", "held held"],
            waiting.Select(Described));
        Assert.Equal("What now?", Assert.Single(waiting.OfType<WaitingItem.Question>()).Asked?.Text);
    }

    [Fact]
    [Trait("Category", "Postgres")]
    public async Task A_run_row_carries_its_document()
    {
        var task = await TaskAsync("document", "delivered", hours: 1);
        await RunAsync("document-20261228101500", task, "implement", hoursAgo: 3, document: "kept");
        await RunAsync("document-20261228111500", task, "fix", hoursAgo: 2, document: "linked");
        await RunAsync("document-20261228121500", task, "review", hoursAgo: 1);

        var detail = await _queries.FindTaskAsync(new TaskKey(task), Ct);

        Assert.Equal(
            new AgentDocumentOutcome?[] { AgentDocumentOutcome.Kept, AgentDocumentOutcome.Linked, null },
            detail!.Runs.Select(run => run.Document));
    }

    [Fact]
    [Trait("Category", "Postgres")]
    public async Task A_task_carries_the_newest_text_of_its_pull_request()
    {
        var task = await TaskAsync("text", "delivered", hours: 1);
        var other = await TaskAsync("no-text", "delivered", hours: 1);
        var update = new UpdatePullRequestPayload(Draft("second"), Number: 1);
        var open = new OpenPullRequestPayload(Draft("first"));
        var waiting = new UpdatePullRequestPayload(Draft("third"), Number: 1);
        var comment = new PostCommentPayload(RepositoryId.Parse("test/sample"), IssueTarget.Issue(1), "A comment");

        await ActionAsync(task, seq: 2, OutboxActionType.OpenPullRequest, update, OutboxStatusNames.Done);
        await ActionAsync(task, seq: 1, OutboxActionType.OpenPullRequest, open, OutboxStatusNames.Done);
        await ActionAsync(task, seq: 3, OutboxActionType.OpenPullRequest, waiting, OutboxStatusNames.Pending);
        await ActionAsync(other, seq: 1, OutboxActionType.PostComment, comment, OutboxStatusNames.Done);

        Assert.Equal("second", (await _queries.FindTaskAsync(new TaskKey(task), Ct))!.PullRequestText);
        Assert.Null((await _queries.FindTaskAsync(new TaskKey(other), Ct))!.PullRequestText);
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

    private async Task<long> TaskAsync(
        string slug, string state, int hours, string? mergeState = null, int attempt = 1) => await Scalar<long>(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, attempt, state_since,
            pull_request_number, pull_request_url, merge_state)
        values ('file', @slug, @slug, 'chore', 'test/sample', 'main', @slug, 'spec', @state, @attempt,
            now() - make_interval(hours => @hours), @number, @url, @mergeState)
        returning id
        """,
        new
        {
            slug,
            state,
            hours,
            attempt,
            mergeState,
            number = mergeState is null ? (int?)null : 1,
            url = mergeState is null ? null : "https://example.invalid/pr/1",
        });

    private async Task<string> RunAsync(
        string id, long task, string kind, int attempt = 1, string? question = null, int hoursAgo = 0, string? document = null)
    {
        await Execute(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
                result, document)
            values (@id, @task, @attempt, @kind, 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image', 'runc', 0,
                now() - make_interval(hours => @hoursAgo), 1, 'no_changes', '/records/a',
                case when @question::text is not null
                    then jsonb_build_object('question', @question::text, 'askedAt', now()) end, @document)
            """,
            new { id, task, kind, attempt, question, hoursAgo, document });
        return id;
    }

    private static PullRequestDraft Draft(string body) => new(
        RepositoryId.Parse("test/sample"), AgentBranch.Parse("agent/text"), BranchName.Parse("main"),
        TaskTitle.Parse("Show the text"), body);

    private Task ActionAsync(long task, int seq, OutboxActionType type, object payload, string status) => Execute(
        """
        insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload, status, updated_at)
        values (@task, 1, @seq, @type, @key, @payload::jsonb, @status, now() + make_interval(mins => @seq))
        """,
        new
        {
            task,
            seq,
            type = OutboxActionTypeNames.Name(type),
            key = $"{task}/{seq}",
            payload = OutboxPayloadCodec.Serialize(payload),
            status,
        });

    private Task MergeDecisionAsync(long task, string reviewRun) => Execute(
        """
        insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at)
        values (@task, 'merge', 'code', 'merge_as_is', @reviewRun, now())
        """,
        new { task, reviewRun });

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

    private async Task<long> SweepAsync()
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
        return job;
    }

    private async Task FindingAsync(long job, int hours, string? decision = null)
    {
        var finding = await Scalar<long>(
            """
            insert into findings (source, run_id, job_id, repo, text, verdict, verdict_reason, triaged_at)
            values ('sweep', 'night-20261224010000-sweep-1', @job, 'test/sample', 'A problem', 'file', 'It is real', now())
            returning id
            """,
            new { job });
        await Execute(
            """
            insert into decisions (finding_id, action, category, proposal, proposed_at, decision, decided_at)
            values (@finding, 'file_finding', 'finding', 'file', now() - make_interval(hours => @hours), @decision,
                case when @decision::text is not null then now() end)
            """,
            new { finding, hours, decision });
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
