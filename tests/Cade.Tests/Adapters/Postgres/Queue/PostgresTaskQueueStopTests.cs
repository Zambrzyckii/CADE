using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Queue;

[Trait("Category", "Postgres")]
public sealed class PostgresTaskQueueStopTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";

    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(60);

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<TaskKey> QueuedAsync()
    {
        var spec = TaskSpec.Parse(TaskId.Parse("sample"), TaskFile, "sample");
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(TaskSource.File, "sample", spec, RepositoryId.Parse("test/sample"), BranchName.Parse("main"), 0), Ct);
        return enqueued.Key;
    }

    private async Task<Claim> ClaimedAsync()
    {
        await QueuedAsync();
        return await _queue.ClaimAsync("w1", LeaseDuration, Ct) ?? throw new InvalidOperationException("Nothing was claimed.");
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

    private Task<string?> TaskRow() => Scalar<string>("select to_jsonb(t)::text from tasks t");

    private Task ActionAsync(TaskKey task, int attempt, int seq, OutboxActionType type) => Execute(
        """
        insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload)
        values (@task, @attempt, @seq, @type, @key, '{}')
        """,
        new { task = task.Value, attempt, seq, type = OutboxActionTypeNames.Name(type), key = $"{task}/{seq}" });

    private Task<string?> ActionStatuses() => Scalar<string>("select string_agg(status, ',' order by seq) from outbox_actions");

    [Fact]
    public async Task A_stop_skips_the_waiting_commands_of_its_attempt()
    {
        var claim = await ClaimedAsync();
        var (task, attempt) = (claim.Lease.TaskKey, claim.Lease.Attempt);
        await ActionAsync(task, attempt, seq: 1, OutboxActionType.PostCommand);
        await ActionAsync(task, attempt, seq: 2, OutboxActionType.PostComment);
        await ActionAsync(task, attempt - 1, seq: 3, OutboxActionType.PostCommand);

        await _queue.StopAsync(task, attempt + 1, Ct);
        Assert.Equal("pending,pending,pending", await ActionStatuses());

        await _queue.StopAsync(task, attempt, Ct);
        Assert.Equal("skipped,pending,pending", await ActionStatuses());
    }

    [Fact]
    public async Task A_stop_does_not_wait_for_a_command_that_is_being_posted()
    {
        var claim = await ClaimedAsync();
        var (task, attempt) = (claim.Lease.TaskKey, claim.Lease.Attempt);
        await ActionAsync(task, attempt, seq: 1, OutboxActionType.PostCommand);
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await using var posting = await connection.BeginTransactionAsync(Ct);
        await connection.ExecuteAsync("select id from outbox_actions for update", transaction: posting);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));

        var result = await _queue.StopAsync(task, attempt, limit.Token);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.Running, To: TaskState.NeedsHuman), result);
        Assert.Equal("pending", await ActionStatuses());
    }

    [Fact]
    public async Task A_stop_takes_the_lease_and_names_the_reason()
    {
        var claim = await ClaimedAsync();

        var result = await _queue.StopAsync(claim.Lease.TaskKey, claim.Lease.Attempt, Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.Running, To: TaskState.NeedsHuman), result);
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks"));
        Assert.Equal("stopped by the owner", await Scalar<string>("select status_reason from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
        Assert.True(await Scalar<bool>("select lease_expires_at is null from tasks"));
        await Assert.ThrowsAsync<LeaseLostException>(() => _queue.RenewAsync(claim.Lease, LeaseDuration, Ct));
    }

    [Fact]
    public async Task A_stop_takes_a_task_in_the_queue()
    {
        var task = await QueuedAsync();

        var result = await _queue.StopAsync(task, 0, Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.Queued, To: TaskState.NeedsHuman), result);
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task A_stop_of_another_attempt_changes_nothing()
    {
        var claim = await ClaimedAsync();
        var before = await TaskRow();

        var earlier = await _queue.StopAsync(claim.Lease.TaskKey, claim.Lease.Attempt - 1, Ct);
        var later = await _queue.StopAsync(claim.Lease.TaskKey, claim.Lease.Attempt + 1, Ct);

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Running), earlier);
        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Running), later);
        Assert.Equal(before, await TaskRow());
    }

    [Theory]
    [InlineData(TaskState.AwaitingAnswer)]
    [InlineData(TaskState.Delivering)]
    [InlineData(TaskState.Delivered)]
    [InlineData(TaskState.NeedsHuman)]
    public async Task A_stop_of_a_state_outside_the_list_changes_nothing(TaskState state)
    {
        var claim = await ClaimedAsync();
        await Execute(
            "update tasks set status = @status, lease_owner = null, lease_expires_at = null",
            new { status = TaskStateNames.Name(state) });
        var before = await TaskRow();

        var result = await _queue.StopAsync(claim.Lease.TaskKey, claim.Lease.Attempt, Ct);

        Assert.Equal(new TransitionResult.NotApplicable(state), result);
        Assert.Equal(before, await TaskRow());
    }

    [Fact]
    public async Task A_stop_of_no_task_is_missing()
    {
        var result = await _queue.StopAsync(new TaskKey(1), 0, Ct);

        Assert.Equal(new TransitionResult.Missing(), result);
    }
}
