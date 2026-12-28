using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Delivery;

[Trait("Category", "Postgres")]
public sealed class MergeStateTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string PushedSha = "0123456789abcdef0123456789abcdef01234567";
    private const string OwnerSha = "89abcdef0123456789abcdef0123456789abcdef";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly DateTimeOffset Changed = new(2026, 12, 12, 10, 30, 0, TimeSpan.Zero);

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private PostgresDeliveryLedger _deliveries = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _deliveries = new PostgresDeliveryLedger(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PullRequestSnapshot Merged(string head = PushedSha) =>
        new(PullRequestState.Merged, CommitId.Parse(head), Changed);

    private static PullRequestSnapshot Closed() => new(PullRequestState.Closed, CommitId.Parse(PushedSha), Changed);

    private async Task<long> QueuedAsync(string slug, params string[] dependsOn)
    {
        var markdown = dependsOn.Length == 0
            ? TaskFile
            : TaskFile + "\n## Depends on\n" + string.Join("\n", dependsOn.Select(d => $"- {d}")) + "\n";
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, slug, TaskSpec.Parse(TaskId.Parse(slug), markdown, slug), Repository, BranchName.Parse("main"),
                0),
            Ct);
        return enqueued.Key.Value;
    }

    private async Task<long> DeliveredAsync(string slug, int pullRequest)
    {
        var id = await QueuedAsync(slug);
        await Execute(
            """
            update tasks
            set status = 'delivered', pushed_sha = @sha, pull_request_number = @number,
                pull_request_url = @url, merge_state = 'open'
            where id = @id
            """,
            new { id, sha = PushedSha, number = pullRequest, url = $"https://example.invalid/pr/{pullRequest}" });
        return id;
    }

    private Task OpenDecisionAsync(long taskId) => Execute(
        """
        insert into decisions (task_id, action, category, proposal, proposed_at, reviewed_sha)
        values (@taskId, 'merge', 'docs', 'merge_as_is', now() - interval '1 minute', @reviewedSha)
        """,
        new { taskId, reviewedSha = PushedSha });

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

    private Task<string?> MergeStateOf(long id) => Scalar<string>("select merge_state from tasks where id = @id", new { id });

    private Task<string?> VerdictOf(long taskId) =>
        Scalar<string>("select decision from decisions where task_id = @taskId", new { taskId });

    [Fact]
    public async Task Merge_at_the_pushed_commit_is_merged_as_is()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Merged(), [], Ct);

        Assert.Equal("merged", await MergeStateOf(id));
        Assert.Equal(PushedSha, await Scalar<string>("select merged_sha from tasks where id = @id", new { id }));
        Assert.Equal(
            Changed.UtcDateTime, await Scalar<DateTime>("select merge_changed_at from tasks where id = @id", new { id }));
        Assert.Equal("merged_as_is", await VerdictOf(id));
        Assert.True(await Scalar<bool>("select decided_at is not null from decisions where task_id = @id", new { id }));
        Assert.Equal("delivered", await Scalar<string>("select status from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Merge_after_owner_commits_is_merged_after_changes()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Merged(OwnerSha), [], Ct);

        Assert.Equal("merged", await MergeStateOf(id));
        Assert.Equal(OwnerSha, await Scalar<string>("select merged_sha from tasks where id = @id", new { id }));
        Assert.Equal("merged_after_changes", await VerdictOf(id));
    }

    private Task CommandAsync(
        long taskId, long commentId, string command, string appliedAt, DateTimeOffset? commentedAt = null) => Execute(
        """
        insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at, applied_at)
        values (@commentId, @taskId, 1, @command, 'Use a shorter name.', @commentedAt, now() + @appliedAt::interval)
        """,
        new { taskId, commentId, command, appliedAt, commentedAt = (commentedAt ?? Changed.AddMinutes(-5)).UtcDateTime });

    [Fact]
    public async Task Merge_after_a_fix_command_at_the_reviewed_commit_is_merged_after_changes()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);
        await CommandAsync(id, 100, "fix", "0 seconds");

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Merged(), [], Ct);

        Assert.Equal(PushedSha, await Scalar<string>("select merged_sha from tasks where id = @id", new { id }));
        Assert.Equal("merged_after_changes", await VerdictOf(id));
    }

    [Fact]
    public async Task Fix_command_applied_before_the_merge_is_recorded_is_merged_after_changes()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);
        await CommandAsync(id, 100, "fix", "0 seconds", Changed.AddMinutes(5));

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Merged(), [], Ct);

        Assert.Equal("merged_after_changes", await VerdictOf(id));
    }

    [Fact]
    public async Task Merge_without_a_fix_command_stays_merged_as_is()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);
        await CommandAsync(id, 100, "answer", "0 seconds");
        await CommandAsync(id, 101, "retry", "0 seconds");

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Merged(), [], Ct);

        Assert.Equal("merged_as_is", await VerdictOf(id));
    }

    [Fact]
    public async Task Fix_command_of_another_task_does_not_change_the_verdict()
    {
        var id = await DeliveredAsync("sample", 1);
        var other = await DeliveredAsync("other-task", 2);
        await OpenDecisionAsync(id);
        await CommandAsync(other, 100, "fix", "0 seconds");

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Merged(), [], Ct);

        Assert.Equal("merged_as_is", await VerdictOf(id));
    }

    [Fact]
    public async Task Closed_after_a_fix_command_still_records_closed()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);
        await CommandAsync(id, 100, "fix", "0 seconds");

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Closed(), [], Ct);

        Assert.Equal("closed", await VerdictOf(id));
    }

    [Fact]
    public async Task Closed_pull_request_records_closed()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(id), Closed(), [], Ct);

        Assert.Equal("closed", await MergeStateOf(id));
        Assert.Null(await Scalar<string>("select merged_sha from tasks where id = @id", new { id }));
        Assert.Equal(
            Changed.UtcDateTime, await Scalar<DateTime>("select merge_changed_at from tasks where id = @id", new { id }));
        Assert.Equal("closed", await VerdictOf(id));
    }

    [Fact]
    public async Task Merged_dependency_makes_the_dependent_claimable()
    {
        var a = await DeliveredAsync("task-a", 1);
        await QueuedAsync("task-b", "task-a");
        Assert.Null(await _queue.ClaimAsync("w1", TimeSpan.FromSeconds(60), Ct));

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(a), Merged(), [], Ct);

        var claim = await _queue.ClaimAsync("w1", TimeSpan.FromSeconds(60), Ct);
        Assert.Equal("task-b", claim?.Task.Spec.Id.Value);
    }

    [Fact]
    public async Task Closed_dependency_sends_queued_dependents_to_needs_human()
    {
        var a = await DeliveredAsync("task-a", 1);
        var b = await QueuedAsync("task-b", "task-a");
        var other = await QueuedAsync("task-c");

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(a), Closed(), [], Ct);
        var parked = await _deliveries.ParkBlockedTasksAsync(Ct);

        var blocked = Assert.Single(parked);
        Assert.Equal("task-b", blocked.Id.Value);
        Assert.Equal("task-a", blocked.Dependency.Value);
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks where id = @b", new { b }));
        Assert.Equal(
            "dependency task-a was closed without merge",
            await Scalar<string>("select status_reason from tasks where id = @b", new { b }));
        Assert.Equal("queued", await Scalar<string>("select status from tasks where id = @other", new { other }));
    }

    [Fact]
    public async Task Retried_dependent_of_a_closed_task_goes_back_to_needs_human()
    {
        var a = await DeliveredAsync("task-a", 1);
        await QueuedAsync("task-b", "task-a");
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(a), Closed(), [], Ct);
        await _deliveries.ParkBlockedTasksAsync(Ct);
        await _queue.RetryAsync(TaskId.Parse("task-b"), Ct);
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = 'task-b'"));

        var parked = await _deliveries.ParkBlockedTasksAsync(Ct);

        var blocked = Assert.Single(parked);
        Assert.Equal("task-b", blocked.Id.Value);
        Assert.Equal("task-a", blocked.Dependency.Value);
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks where slug = 'task-b'"));
        Assert.Equal(
            "dependency task-a was closed without merge",
            await Scalar<string>("select status_reason from tasks where slug = 'task-b'"));
    }

    [Fact]
    public async Task Task_enqueued_after_its_dependency_closed_goes_to_needs_human()
    {
        var a = await DeliveredAsync("task-a", 1);
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(a), Closed(), [], Ct);
        await QueuedAsync("task-b", "task-a");
        await QueuedAsync("task-c");

        var parked = await _deliveries.ParkBlockedTasksAsync(Ct);

        Assert.Equal(["task-b"], parked.Select(task => task.Id.Value));
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks where slug = 'task-b'"));
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = 'task-c'"));
    }

    [Fact]
    public async Task Parking_leaves_tasks_without_a_closed_dependency_alone()
    {
        await DeliveredAsync("task-a", 1);
        var merged = await DeliveredAsync("task-m", 2);
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(merged), Merged(), [], Ct);
        await QueuedAsync("task-b", "task-a");
        await QueuedAsync("task-c", "task-m");

        var parked = await _deliveries.ParkBlockedTasksAsync(Ct);

        Assert.Empty(parked);
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = 'task-b'"));
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = 'task-c'"));
    }

    [Fact]
    public async Task Open_state_changes_nothing()
    {
        var id = await DeliveredAsync("sample", 1);
        await OpenDecisionAsync(id);

        await _deliveries.RecordPullRequestStateAsync(
            new TaskKey(id), new PullRequestSnapshot(PullRequestState.Open, CommitId.Parse(OwnerSha), null), [], Ct);

        Assert.Equal("open", await MergeStateOf(id));
        Assert.Null(await Scalar<string>("select merged_sha from tasks where id = @id", new { id }));
        Assert.Null(await Scalar<DateTime?>("select merge_changed_at from tasks where id = @id", new { id }));
        Assert.Null(await VerdictOf(id));
    }

    private static NewOutboxAction Finished(int pullRequest) => new(
        OutboxActionType.RemoveLabels,
        new RemoveLabelsPayload(Repository, IssueTarget.Issue(pullRequest), [WritableLabel.AwaitingOwner]),
        OutboxPurpose.For("finished"));

    [Fact]
    public async Task Finished_pull_request_loses_the_awaiting_owner_label()
    {
        var merged = await DeliveredAsync("task-a", 1);
        var open = await DeliveredAsync("task-b", 2);
        var attempt = await Scalar<int>("select attempt from tasks where id = @merged", new { merged });

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(merged), Merged(), [Finished(1)], Ct);
        await _deliveries.RecordPullRequestStateAsync(
            new TaskKey(open), new PullRequestSnapshot(PullRequestState.Open, CommitId.Parse(OwnerSha), null), [Finished(2)], Ct);
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(merged), Closed(), [Finished(1)], Ct);

        Assert.Equal(
            $"task/{merged}/attempt/{attempt}/remove_labels/finished",
            await Scalar<string>("select string_agg(idempotency_key, ',') from outbox_actions"));
        Assert.Equal(0, await Scalar<int>("select count(*)::int from outbox_actions where task_id = @open", new { open }));
    }

    [Fact]
    public async Task Recording_a_second_state_keeps_the_first()
    {
        var a = await DeliveredAsync("task-a", 1);
        await QueuedAsync("task-b", "task-a");
        await OpenDecisionAsync(a);
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(a), Merged(), [], Ct);

        await _deliveries.RecordPullRequestStateAsync(new TaskKey(a), Closed(), [], Ct);
        await _deliveries.ParkBlockedTasksAsync(Ct);

        Assert.Equal("merged", await MergeStateOf(a));
        Assert.Equal("merged_as_is", await VerdictOf(a));
        Assert.Equal("queued", await Scalar<string>("select status from tasks where slug = 'task-b'"));
    }

    [Fact]
    public async Task A_pull_request_finds_the_state_of_its_newest_task()
    {
        var older = await DeliveredAsync("task-a", 7);
        await DeliveredAsync("task-b", 7);
        await Execute("update tasks set repo = 'Acme/Widgets'");
        await Execute("update tasks set status = 'needs_human' where id = @older", new { older });
        var asked = RepositoryId.Parse("acme/widgets");

        var state = await _deliveries.FindTaskStateAsync(asked, new PullRequestNumber(7), Ct);
        var withoutTask = await _deliveries.FindTaskStateAsync(asked, new PullRequestNumber(8), Ct);

        Assert.Equal(TaskState.Delivered, state);
        Assert.Null(withoutTask);
    }

    [Fact]
    public async Task Open_deliveries_list_only_open_pull_requests()
    {
        var open = await DeliveredAsync("task-open", 11);
        var merged = await DeliveredAsync("task-merged", 12);
        var closed = await DeliveredAsync("task-closed", 13);
        await QueuedAsync("task-queued");
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(merged), Merged(), [], Ct);
        await _deliveries.RecordPullRequestStateAsync(new TaskKey(closed), Closed(), [], Ct);

        var deliveries = await _deliveries.OpenDeliveriesAsync(Ct);

        var delivery = Assert.Single(deliveries);
        Assert.Equal(open, delivery.TaskKey.Value);
        Assert.Equal("task-open", delivery.Task.Value);
        Assert.Equal(Repository, delivery.Repository);
        Assert.Equal(new PullRequestNumber(11), delivery.PullRequestNumber);
        Assert.Equal(PushedSha, delivery.PushedCommit.Value);
    }

    [Fact]
    public async Task Open_deliveries_carry_the_state_the_attempt_and_the_state_since()
    {
        var id = await DeliveredAsync("task-open", 11);
        await using (var connection = await _database.DataSource.OpenConnectionAsync(Ct))
        {
            await connection.ExecuteAsync(
                "update tasks set status = 'queued', attempt = 2, state_since = '2026-12-14 10:00:00+00' where id = @id",
                new { id });
        }

        var delivery = Assert.Single(await _deliveries.OpenDeliveriesAsync(Ct));

        Assert.Equal(TaskState.Queued, delivery.State);
        Assert.Equal(2, delivery.Attempt);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero), delivery.StateSince);
    }

    [Fact]
    public async Task Open_delivery_without_a_pushed_commit_is_stored_data()
    {
        var id = await DeliveredAsync("task-open", 11);
        await Execute("update tasks set pushed_sha = null where id = @id", new { id });

        var error = await Assert.ThrowsAsync<StoredDataException>(() => _deliveries.OpenDeliveriesAsync(Ct));

        Assert.Contains("pushed_sha", error.Message);
        Assert.Contains("pushed_sha is invalid: Commit id is missing", error.Message);
    }
}
