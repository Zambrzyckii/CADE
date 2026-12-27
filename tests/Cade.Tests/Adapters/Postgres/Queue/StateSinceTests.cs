using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Queue;

[Trait("Category", "Postgres")]
public sealed class StateSinceTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string BaseSha = "0123456789abcdef0123456789abcdef01234567";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(60);

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private PostgresDeliveryLedger _deliveries = null!;
    private PostgresOutboxStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _deliveries = new PostgresDeliveryLedger(_database.DataSource);
        _store = new PostgresOutboxStore(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static NewOutboxAction PushAction() => new(
        OutboxActionType.PushBranch,
        new PushBranchPayload(
            Repository: Repository,
            Workspace: WorkspaceLocation.Parse("/data/workspaces/sample"),
            Branch: AgentBranch.Parse("agent/sample"),
            BaseCommit: CommitId.Parse(BaseSha),
            Commit: CommitId.Parse(HeadSha),
            Mode: PushMode.Force));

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

    private async Task<Claim> ClaimedAsync(string slug = "sample")
    {
        await QueuedAsync(slug);
        return await _queue.ClaimAsync("w1", LeaseDuration, Ct) ?? throw new InvalidOperationException("Nothing was claimed.");
    }

    private async Task<long> DeliveredAsync(string slug, int pullRequest, string mergeState = "open")
    {
        var id = await QueuedAsync(slug);
        await Execute(
            """
            update tasks
            set status = 'delivered', state_since = now(), pushed_sha = @sha, pull_request_number = @number,
                pull_request_url = @url, merge_state = @mergeState
            where id = @id
            """,
            new { id, sha = BaseSha, number = pullRequest, url = $"https://example.invalid/pr/{pullRequest}", mergeState });
        return id;
    }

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

    private Task MakeStale() => Execute("update tasks set state_since = now() - interval '1 hour'");

    private Task<double> SecondsInState(string slug) => Scalar<double>(
        "select extract(epoch from (now() - state_since))::float8 from tasks where slug = @slug", new { slug });

    private async Task AssertFresh(string slug = "sample")
    {
        Assert.InRange(await SecondsInState(slug), -5, 5);
    }

    [Fact]
    public async Task Claim_sets_state_since()
    {
        await QueuedAsync("sample");
        await MakeStale();

        await _queue.ClaimAsync("w1", LeaseDuration, Ct);

        await AssertFresh();
    }

    [Fact]
    public async Task Transition_sets_state_since()
    {
        var claim = await ClaimedAsync();
        await MakeStale();

        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.Verifying, null, [], Ct);

        await AssertFresh();
    }

    [Fact]
    public async Task Requeue_sets_state_since()
    {
        var claim = await ClaimedAsync();
        await MakeStale();

        var state = await _queue.RequeueAsync(
            claim.Lease, TaskState.Running, "retry later", TimeSpan.Zero, spendsAttempt: true, Ct);

        Assert.Equal(TaskState.Queued, state);
        await AssertFresh();
    }

    [Fact]
    public async Task Graceful_stop_sets_state_since()
    {
        var claim = await ClaimedAsync();
        await MakeStale();

        await _queue.RequeueAsync(claim.Lease, TaskState.Running, "worker stopped", TimeSpan.Zero, spendsAttempt: false, Ct);

        await AssertFresh();
    }

    [Fact]
    public async Task Reap_sets_state_since()
    {
        await ClaimedAsync();
        await Execute("update tasks set lease_expires_at = now() - interval '1 minute'");
        await MakeStale();

        var reaped = await _queue.ReapAsync(Ct);

        Assert.Single(reaped);
        await AssertFresh();
    }

    [Fact]
    public async Task Retry_sets_state_since()
    {
        var claim = await ClaimedAsync();
        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.NeedsHuman, "stuck", [], Ct);
        await MakeStale();

        var result = await _queue.RetryAsync(TaskId.Parse("sample"), Ct);

        Assert.IsType<TransitionResult.Applied>(result);
        await AssertFresh();
    }

    [Fact]
    public async Task Stop_sets_state_since()
    {
        var claim = await ClaimedAsync();
        await MakeStale();

        var result = await _queue.StopAsync(claim.Lease.TaskKey, claim.Lease.Attempt, Ct);

        Assert.IsType<TransitionResult.Applied>(result);
        await AssertFresh();
    }

    [Fact]
    public async Task Outbox_completion_sets_state_since()
    {
        var claim = await ClaimedAsync();
        TaskState[] path = [TaskState.Verifying, TaskState.Reviewing, TaskState.Gated, TaskState.Delivering];
        var from = TaskState.Running;
        foreach (var to in path)
        {
            await _queue.TransitionAsync(claim.Lease, from, to, null, to == TaskState.Delivering ? [PushAction()] : [], Ct);
            from = to;
        }

        await MakeStale();

        await using (var outbox = await _store.ClaimNextAsync(Ct))
        {
            await outbox!.CompleteAsync(new OutboxResult.Done(), Ct);
        }

        Assert.Equal("delivered", await Scalar<string>("select status from tasks"));
        await AssertFresh();
    }

    [Fact]
    public async Task Outbox_failure_sets_state_since()
    {
        var claim = await ClaimedAsync();
        TaskState[] path = [TaskState.Verifying, TaskState.Reviewing, TaskState.Gated, TaskState.Delivering];
        var from = TaskState.Running;
        foreach (var to in path)
        {
            await _queue.TransitionAsync(claim.Lease, from, to, null, to == TaskState.Delivering ? [PushAction()] : [], Ct);
            from = to;
        }

        await MakeStale();

        await using (var outbox = await _store.ClaimNextAsync(Ct))
        {
            await outbox!.FailAsync("GitHub is down", null, Ct);
        }

        Assert.Equal("needs_human", await Scalar<string>("select status from tasks"));
        await AssertFresh();
    }

    [Fact]
    public async Task Closed_pull_request_sets_state_since_of_its_dependents()
    {
        var dependency = await DeliveredAsync("task-a", 1);
        await QueuedAsync("task-b", "task-a");
        await MakeStale();

        await _deliveries.RecordPullRequestStateAsync(
            new TaskKey(dependency), new PullRequestSnapshot(PullRequestState.Closed, CommitId.Parse(BaseSha), null), [], Ct);
        var parked = await _deliveries.ParkBlockedTasksAsync(Ct);

        var blocked = Assert.Single(parked);
        Assert.Equal("task-b", blocked.Id.Value);
        Assert.Equal("task-a", blocked.Dependency.Value);
        await AssertFresh("task-b");
        Assert.True(await SecondsInState("task-a") > 3000);
    }

    [Fact]
    public async Task Parking_sets_state_since()
    {
        await DeliveredAsync("task-a", 1, "closed");
        await QueuedAsync("task-b", "task-a");
        await MakeStale();

        var parked = await _deliveries.ParkBlockedTasksAsync(Ct);

        Assert.Single(parked);
        await AssertFresh("task-b");
    }

    [Fact]
    public async Task Lease_renewal_keeps_state_since()
    {
        var claim = await ClaimedAsync();
        await MakeStale();

        await _queue.RenewAsync(claim.Lease, LeaseDuration, Ct);

        Assert.True(await SecondsInState("sample") > 3000);
    }
}
