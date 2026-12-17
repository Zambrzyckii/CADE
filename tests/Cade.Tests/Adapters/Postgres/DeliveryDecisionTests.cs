using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres;

[Trait("Category", "Postgres")]
public sealed class DeliveryDecisionTests : IAsyncLifetime
{
    private const string TaskFile = "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string Worker = "w1";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly RunId ReviewRun = RunId.For(TaskId.Parse("sample"), new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero), RunKind.Review, 1);

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private long _taskId;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _taskId = (await _queue.EnqueueAsync(
            new NewTask(TaskSource.File, "sample", TaskSpec.Parse(TaskId.Parse("sample"), TaskFile, "sample"), Repository, BranchName.Parse("main"), 0),
            Ct)).TaskId;
        await Execute(
            "update tasks set status = 'gated', attempt = 1, lease_owner = @Worker, lease_expires_at = now() + interval '1 minute' where id = @_taskId",
            new { Worker, _taskId });
        await InsertReviewRunAsync("""{ "recordedAt": "2026-12-12T09:30:00Z" }""");
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Lease Lease(string holder = Worker) => new(_taskId, 1, holder);

    private static MergeProposal Proposal() => new("docs", MergeRecommendation.MergeAsIs, ReviewRun);

    private static NewOutboxAction[] Actions() =>
    [
        new(OutboxActionType.AddLabels, new AddLabelsPayload(Repository, IssueTarget.Issue(3), [AgentLabels.Routine]), "gate"),
        new(OutboxActionType.PostComment, new PostCommentPayload(Repository, IssueTarget.Issue(3), "gate text"), "gate"),
    ];

    private async Task InsertReviewRunAsync(string result) => await Execute(
        """
        insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
            agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
            result)
        values (@id, @_taskId, 1, 'review', 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i', 'docker', 0,
            now(), 0, 'reviewed', 'p', @result::jsonb)
        """,
        new { id = ReviewRun.Value, _taskId, result });

    private async Task<T?> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    private async Task Execute(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }

    private Task<int> Count(string table) => Scalar<int>($"select count(*)::int from {table}");

    [Fact]
    public async Task Decision_is_written_with_the_delivery_or_not_at_all()
    {
        await Assert.ThrowsAsync<LeaseLostException>(() => _queue.DeliverAsync(Lease("thief"), Proposal(), Actions(), Ct));

        Assert.Equal(0, await Count("decisions"));
        Assert.Equal(0, await Count("outbox_actions"));
        Assert.Equal("gated", await Scalar<string>("select status from tasks"));

        await _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct);

        Assert.Equal("delivering", await Scalar<string>("select status from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
        Assert.Equal(
            "merge,docs,merge_as_is," + ReviewRun.Value,
            await Scalar<string>("select action || ',' || category || ',' || proposal || ',' || proposal_run_id from decisions"));
        Assert.Null(await Scalar<string>("select decision from decisions"));
        Assert.Equal("add_labels,post_comment", await Scalar<string>("select string_agg(type, ',' order by seq) from outbox_actions"));
        Assert.Equal(
            $"task/{_taskId}/attempt/1/add_labels/gate,task/{_taskId}/attempt/1/post_comment/gate",
            await Scalar<string>("select string_agg(idempotency_key, ',' order by seq) from outbox_actions"));
    }

    [Fact]
    public async Task Needs_owner_recommendation_is_stored_by_its_name()
    {
        await _queue.DeliverAsync(Lease(), Proposal() with { Recommendation = MergeRecommendation.NeedsOwner }, [], Ct);

        Assert.Equal("needs_owner", await Scalar<string>("select proposal from decisions"));
    }

    [Fact]
    public async Task Proposal_time_is_the_verdict_time()
    {
        await Execute("update runs set result = jsonb_build_object('recordedAt', now() - interval '1 hour') where id = @id", new { id = ReviewRun.Value });
        var recorded = await Scalar<DateTime>("select (result->>'recordedAt')::timestamptz from runs where id = @id", new { id = ReviewRun.Value });

        await _queue.DeliverAsync(Lease(), Proposal(), [], Ct);

        Assert.Equal(recorded, await Scalar<DateTime>("select proposed_at from decisions"));
        Assert.True(await Scalar<bool>("select proposed_at < now() - interval '59 minutes' from decisions"));
    }

    private const string OpenDecision =
        "insert into decisions (task_id, action, category, proposal, proposal_run_id, proposed_at) "
        + "values (@_taskId, 'merge', 'code', 'needs_owner', 'old-run', now() - interval '1 day')";

    private async Task InsertOldRunAndDecisionAsync()
    {
        await Execute(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
                result)
            values ('old-run', @_taskId, 1, 'review', 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i',
                'docker', 0,
                now(), 0, 'reviewed', 'p', '{ "recordedAt": "2026-12-11T09:30:00Z" }'::jsonb)
            """,
            new { _taskId });
        await Execute(OpenDecision, new { _taskId });
    }

    [Fact]
    public async Task Second_delivery_of_a_pull_request_writes_no_second_decision()
    {
        await InsertOldRunAndDecisionAsync();
        await Execute("update tasks set merge_state = 'open' where id = @_taskId", new { _taskId });

        await _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct);

        Assert.Equal(1, await Count("decisions"));
        Assert.Equal("code,needs_owner,old-run", await Scalar<string>("select category || ',' || proposal || ',' || proposal_run_id from decisions"));
        Assert.Equal("delivering", await Scalar<string>("select status from tasks"));
        Assert.Equal(2, await Count("outbox_actions"));
    }

    [Fact]
    public async Task Delivery_after_a_failed_one_replaces_the_open_proposal()
    {
        await InsertOldRunAndDecisionAsync();

        await _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct);

        Assert.Equal(1, await Count("decisions"));
        Assert.Equal(
            "docs,merge_as_is," + ReviewRun.Value,
            await Scalar<string>("select category || ',' || proposal || ',' || proposal_run_id from decisions"));
        Assert.True(await Scalar<bool>("select proposed_at = '2026-12-12T09:30:00Z'::timestamptz from decisions"));
        Assert.Null(await Scalar<string>("select decision from decisions"));
        Assert.Equal("delivering", await Scalar<string>("select status from tasks"));
        Assert.Equal(2, await Count("outbox_actions"));
    }

    [Fact]
    public async Task Delivery_without_a_proposal_writes_no_decision()
    {
        await _queue.DeliverAsync(Lease(), null, Actions(), Ct);

        Assert.Equal(0, await Count("decisions"));
        Assert.Equal("delivering", await Scalar<string>("select status from tasks"));
        Assert.Equal(2, await Count("outbox_actions"));
    }

    [Fact]
    public async Task Review_run_without_a_verdict_rolls_back()
    {
        await Execute("update runs set result = '{}'::jsonb where id = @id", new { id = ReviewRun.Value });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct));

        Assert.Equal($"Review run {ReviewRun.Value} has no recorded verdict.", error.Message);
        Assert.Equal("gated", await Scalar<string>("select status from tasks"));
        Assert.Equal(0, await Count("decisions"));
        Assert.Equal(0, await Count("outbox_actions"));
    }
}
