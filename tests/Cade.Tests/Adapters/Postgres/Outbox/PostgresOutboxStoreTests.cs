using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Outbox;

[Trait("Category", "Postgres")]
public sealed class PostgresOutboxStoreTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private PostgresOutboxStore _store = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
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

    private async Task<T?> Scalar<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    [Fact]
    public async Task Outbox_write_reports_a_task_that_moved_on()
    {
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                Source: TaskSource.File,
                ExternalId: "sample",
                Spec: TaskSpec.Parse(TaskId.Parse("sample"), TaskFile, "sample"),
                Repository: Repository,
                BaseBranch: BranchName.Parse("main"),
                Priority: 0),
            Ct);
        var claim = await _queue.ClaimAsync("w1", TimeSpan.FromSeconds(60), Ct)
            ?? throw new InvalidOperationException("Nothing was claimed.");
        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.NeedsHuman, "stopped", [], Ct);
        await _queue.RetryAsync(TaskId.Parse("sample"), Ct);
        var report = new PurposedOutboxAction(
            OutboxActionType.PostComment,
            new PostCommentPayload(Repository, IssueTarget.Issue(5), "Body"),
            OutboxPurpose.For("report"));

        var written = await _store.EnqueueForTaskAsync(enqueued.Key, claim.Lease.Attempt, TaskState.NeedsHuman, [report], Ct);

        Assert.Equal(new OutboxWriteResult.TaskMovedOn(TaskState.Queued), written);
        Assert.Equal(0, await Scalar<long>("select count(*) from outbox_actions"));
    }
}
