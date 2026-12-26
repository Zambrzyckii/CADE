using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Policy;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Delivery;

[Trait("Category", "Postgres")]
public sealed class DeliveryDecisionTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string Worker = "w1";
    private const string ReviewedSha = "0123456789abcdef0123456789abcdef01234567";
    private const string ContinuedSha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string EarlierSha = "fedcba9876543210fedcba9876543210fedcba98";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly RunId ReviewRun =
        RunId.For(TaskId.Parse("sample"), new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero), RunRole.Review, 1);
    private static readonly DateTimeOffset MergedAt = new(2026, 12, 12, 11, 0, 0, TimeSpan.Zero);

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private PostgresDeliveryLedger _deliveries = null!;
    private long _taskId;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _deliveries = new PostgresDeliveryLedger(_database.DataSource);
        _taskId = (await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File,
                "sample",
                TaskSpec.Parse(TaskId.Parse("sample"), TaskFile, "sample"),
                Repository,
                BranchName.Parse("main"),
                0),
            Ct)).Key.Value;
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

    private Lease Lease(string holder = Worker) => new(new TaskKey(_taskId), 1, holder);

    private static MergeProposal Proposal() => new("docs", MergeRecommendation.MergeAsIs, ReviewRun);

    private static NewOutboxAction[] Actions() =>
    [
        new(OutboxActionType.AddLabels, new AddLabelsPayload(Repository, IssueTarget.Issue(3), [WritableLabel.Routine]),
            OutboxPurpose.For("gate")),
        new(OutboxActionType.PostComment, new PostCommentPayload(Repository, IssueTarget.Issue(3), "gate text"),
            OutboxPurpose.For("gate")),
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
        Assert.Equal(
            "add_labels,post_comment", await Scalar<string>("select string_agg(type, ',' order by seq) from outbox_actions"));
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
        await Execute(
            "update runs set result = jsonb_build_object('recordedAt', now() - interval '1 hour') where id = @id",
            new { id = ReviewRun.Value });
        var recorded = await Scalar<DateTime>(
            "select (result->>'recordedAt')::timestamptz from runs where id = @id", new { id = ReviewRun.Value });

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
        Assert.Equal(
            "docs,merge_as_is," + ReviewRun.Value,
            await Scalar<string>("select category || ',' || proposal || ',' || proposal_run_id from decisions"));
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
    public async Task Proposal_is_rewritten_when_the_pull_request_is_closed()
    {
        await InsertOldRunAndDecisionAsync();
        await Execute("update tasks set merge_state = 'closed' where id = @_taskId", new { _taskId });
        await Execute(
            "update runs set result = result || jsonb_build_object('commit', @ReviewedSha) where id = @id",
            new { id = ReviewRun.Value, ReviewedSha });

        await _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct);

        Assert.Equal(1, await Count("decisions"));
        Assert.Equal(
            "docs,merge_as_is," + ReviewRun.Value,
            await Scalar<string>("select category || ',' || proposal || ',' || proposal_run_id from decisions"));
        Assert.True(await Scalar<bool>("select proposed_at = '2026-12-12T09:30:00Z'::timestamptz from decisions"));
        Assert.Equal(ReviewedSha, await Scalar<string>("select reviewed_sha from decisions"));
        Assert.Null(await Scalar<string>("select decision from decisions"));
    }

    [Fact]
    public async Task Proposal_is_rewritten_while_the_pull_request_is_open()
    {
        await InsertOldRunAndDecisionAsync();
        await Execute("update decisions set reviewed_sha = @EarlierSha", new { EarlierSha });
        await Execute("update tasks set merge_state = 'open' where id = @_taskId", new { _taskId });
        await Execute(
            "update runs set result = result || jsonb_build_object('commit', @ReviewedSha) where id = @id",
            new { id = ReviewRun.Value, ReviewedSha });

        await _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct);

        Assert.Equal(1, await Count("decisions"));
        Assert.Equal(
            "docs,merge_as_is," + ReviewRun.Value,
            await Scalar<string>("select category || ',' || proposal || ',' || proposal_run_id from decisions"));
        Assert.True(await Scalar<bool>("select proposed_at = '2026-12-12T09:30:00Z'::timestamptz from decisions"));
        Assert.Equal(ReviewedSha, await Scalar<string>("select reviewed_sha from decisions"));
        Assert.Null(await Scalar<string>("select decision from decisions"));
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

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _queue.DeliverAsync(Lease(), Proposal(), Actions(), Ct));

        Assert.Equal($"Review run {ReviewRun.Value} has no recorded verdict.", error.Message);
        Assert.Equal("gated", await Scalar<string>("select status from tasks"));
        Assert.Equal(0, await Count("decisions"));
        Assert.Equal(0, await Count("outbox_actions"));
    }

    private async Task DeliverReviewedCommitAsync()
    {
        await Execute(
            "update runs set result = result || jsonb_build_object('commit', @ReviewedSha) where id = @id",
            new { id = ReviewRun.Value, ReviewedSha });
        await _queue.DeliverAsync(Lease(), Proposal(), [], Ct);
        await Execute(
            """
            update tasks
            set status = 'delivered', pushed_sha = @ReviewedSha, pull_request_number = 7,
                pull_request_url = 'https://example.invalid/pr/7', merge_state = 'open'
            where id = @_taskId
            """,
            new { ReviewedSha, _taskId });
    }

    private Task CommandAsync(string command) => Execute(
        """
        insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at, applied_at)
        values (100, @_taskId, 1, @command, 'Use a shorter name.', '2026-12-12T10:00:00Z', '2026-12-12T10:01:00Z')
        """,
        new { _taskId, command });

    private async Task MergeAtAsync(string head) => await _deliveries.RecordPullRequestStateAsync(
        new TaskKey(_taskId), new PullRequestSnapshot(PullRequestState.Merged, CommitId.Parse(head), MergedAt), [], Ct);

    /// <summary>
    /// The owner pushed a commit, and a /retry with text continued the pull request on top of it.
    /// The call of <see cref="CommandAsync"/> with retry and the update of pushed_sha stand for that course.
    /// </summary>
    [Fact]
    public async Task Owner_push_without_fix_is_merged_after_changes()
    {
        await DeliverReviewedCommitAsync();
        await CommandAsync("retry");
        await Execute("update tasks set pushed_sha = @ContinuedSha where id = @_taskId", new { ContinuedSha, _taskId });

        await MergeAtAsync(ContinuedSha);

        Assert.Equal("merged_after_changes", await Scalar<string>("select decision from decisions"));
    }

    [Fact]
    public async Task Fix_without_a_new_commit_is_merged_after_changes()
    {
        await DeliverReviewedCommitAsync();
        await CommandAsync("fix");

        await MergeAtAsync(ReviewedSha);

        Assert.Equal("merged_after_changes", await Scalar<string>("select decision from decisions"));
    }

    [Fact]
    public async Task Plain_merge_is_merged_as_is()
    {
        await DeliverReviewedCommitAsync();

        await MergeAtAsync(ReviewedSha);

        Assert.Equal(ReviewedSha, await Scalar<string>("select reviewed_sha from decisions"));
        Assert.Equal("merged_as_is", await Scalar<string>("select decision from decisions"));
    }

    /// <summary>The update to gated stands for a first delivery that failed before the pull request existed.</summary>
    [Fact]
    public async Task Replaced_proposal_carries_the_reviewed_commit()
    {
        var earlierRun = RunId.For(
            TaskId.Parse("sample"), new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero), RunRole.Review, 1);
        await Execute(
            """
            insert into runs (id, task_id, attempt, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty,
                agent_cli, agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path,
                result)
            values (@id, @_taskId, 1, 'review', 'main', 'a1', false, 'h1', false, 'Claude Code', '2.1.340', 'm', 'i',
                'docker', 0,
                now(), 0, 'reviewed', 'p', jsonb_build_object('recordedAt', '2026-12-11T09:30:00Z', 'commit', @EarlierSha))
            """,
            new { id = earlierRun.Value, _taskId, EarlierSha });
        await _queue.DeliverAsync(Lease(), Proposal() with { ReviewRun = earlierRun }, [], Ct);
        await Execute(
            """
            update tasks set status = 'gated', lease_owner = @Worker, lease_expires_at = now() + interval '1 minute'
            where id = @_taskId
            """,
            new { Worker, _taskId });

        await DeliverReviewedCommitAsync();
        await MergeAtAsync(ReviewedSha);

        Assert.Equal(ReviewedSha, await Scalar<string>("select reviewed_sha from decisions"));
        Assert.Equal("merged_as_is", await Scalar<string>("select decision from decisions"));
    }
}
