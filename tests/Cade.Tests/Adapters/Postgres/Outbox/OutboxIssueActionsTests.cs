using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Outbox;

[Trait("Category", "Postgres")]
public sealed class OutboxIssueActionsTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string BaseSha = "0123456789abcdef0123456789abcdef01234567";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";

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

    private static PurposedOutboxAction Comment(string purpose) =>
        new(OutboxActionType.PostComment, new PostCommentPayload(Repository, IssueTarget.Issue(5), "Body"),
            OutboxPurpose.For(purpose));

    private static NewOutboxAction PushAction() => new(
        OutboxActionType.PushBranch,
        new PushBranchPayload(
            Repository: Repository,
            Workspace: WorkspaceLocation.Parse("/data/workspaces/sample"),
            Branch: AgentBranch.Parse("agent/sample"),
            BaseCommit: CommitId.Parse(BaseSha),
            Commit: CommitId.Parse(HeadSha),
            Mode: PushMode.Force));

    private static NewOutboxAction PullRequestAction() => new(
        OutboxActionType.OpenPullRequest,
        new OpenPullRequestPayload(new PullRequestDraft(
            Repository, AgentBranch.Parse("agent/sample"), BranchName.Parse("main"), TaskTitle.Parse("Add a sample thing"),
            "body")));

    private async Task<IssueKey> InsertIssue(int number) => new(await Scalar<long>(
        "insert into issues (repo, number) values ('test/sample', @number) returning id", new { number }));

    private async Task<(TaskKey Key, Lease Lease)> NeedsHumanTaskWithActionsAsync(params NewOutboxAction[] actions)
    {
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, "sample", TaskSpec.Parse(TaskId.Parse("sample"), TaskFile, "sample"), Repository,
                BranchName.Parse("main"), 0),
            Ct);
        var claim = await _queue.ClaimAsync("w1", TimeSpan.FromSeconds(60), Ct)
            ?? throw new InvalidOperationException("Nothing was claimed.");
        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.NeedsHuman, "stopped", actions, Ct);
        return (enqueued.Key, claim.Lease);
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

    private async Task<List<int>> SeqsAsync(string where, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return (await connection.QueryAsync<int>(
            $"select seq from outbox_actions where {where} order by seq", parameters)).ToList();
    }

    private Task<string?> StatusOfIssueAction(IssueKey issue, int seq) => Scalar<string>(
        "select status from outbox_actions where issue_id = @issueId and seq = @seq", new { issueId = issue, seq });

    [Fact]
    public async Task Issue_actions_are_written_once_per_key()
    {
        var issue = await InsertIssue(5);

        var first = await _store.EnqueueForIssueAsync(issue, [Comment("no-project")], Ct);
        var second = await _store.EnqueueForIssueAsync(issue, [Comment("no-project")], Ct);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(
            "issue/" + issue + "/post_comment/no-project",
            await Scalar<string>("select idempotency_key from outbox_actions"));
        Assert.Equal(1, await Scalar<long>("select count(*) from outbox_actions"));
    }

    [Fact]
    public async Task Issue_actions_run_in_seq_order()
    {
        var issue = await InsertIssue(5);
        await _store.EnqueueForIssueAsync(issue, [Comment("first"), Comment("second")], Ct);
        await _store.EnqueueForIssueAsync(issue, [Comment("third")], Ct);

        Assert.Equal([1, 2, 3], await SeqsAsync("issue_id = @issue", new { issue }));
        await using (var first = await _store.ClaimNextAsync(Ct))
        {
            Assert.Equal(1, first!.Action.Seq);
            await using var blocked = await _store.ClaimNextAsync(Ct);
            Assert.Null(blocked);
            await first.CompleteAsync(new OutboxResult.Done(), Ct);
        }

        await using var next = await _store.ClaimNextAsync(Ct);
        Assert.Equal(2, next!.Action.Seq);
    }

    [Fact]
    public async Task Task_actions_outside_a_lease_need_the_expected_state()
    {
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, "sample", TaskSpec.Parse(TaskId.Parse("sample"), TaskFile, "sample"), Repository,
                BranchName.Parse("main"), 0),
            Ct);

        var written = await _store.EnqueueForTaskAsync(enqueued.Key, 0, TaskState.NeedsHuman, [Comment("report")], Ct);

        Assert.Equal(new OutboxWriteResult.TaskMovedOn(TaskState.Queued), written);
        Assert.Equal(0, await Scalar<long>("select count(*) from outbox_actions"));
    }

    [Fact]
    public async Task Task_actions_outside_a_lease_follow_the_highest_seq()
    {
        var (id, lease) = await NeedsHumanTaskWithActionsAsync(PushAction(), PullRequestAction());

        var written = await _store.EnqueueForTaskAsync(id, lease.Attempt, TaskState.NeedsHuman, [Comment("report")], Ct);

        Assert.Equal(new OutboxWriteResult.Written(1), written);
        Assert.Equal([1, 2, 3], await SeqsAsync("task_id = @id", new { id }));
        Assert.Equal(
            $"task/{id}/attempt/{lease.Attempt}/post_comment/report",
            await Scalar<string>("select idempotency_key from outbox_actions where seq = 3"));
    }

    [Fact]
    public async Task Concurrent_writes_for_one_task_never_share_a_seq()
    {
        var (id, lease) = await NeedsHumanTaskWithActionsAsync(PushAction(), PullRequestAction());

        var counts = await Task.WhenAll(
            _store.EnqueueForTaskAsync(id, lease.Attempt, TaskState.NeedsHuman, [Comment("one")], Ct),
            _store.EnqueueForTaskAsync(id, lease.Attempt, TaskState.NeedsHuman, [Comment("two")], Ct));

        Assert.Equal([new OutboxWriteResult.Written(1), new OutboxWriteResult.Written(1)], counts);
        Assert.Equal([1, 2, 3, 4], await SeqsAsync("task_id = @id", new { id }));
    }

    [Fact]
    public async Task Issue_action_completes_without_touching_a_task()
    {
        var (id, _) = await NeedsHumanTaskWithActionsAsync();
        var before = await Scalar<DateTime>("select updated_at from tasks where id = @id", new { id });
        var issue = await InsertIssue(5);
        await _store.EnqueueForIssueAsync(issue, [Comment("no-project")], Ct);

        await using (var claim = await _store.ClaimNextAsync(Ct))
        {
            Assert.Null(claim!.Action.TaskKey);
            Assert.Null(claim.Action.Attempt);
            Assert.Equal(issue, claim.Action.IssueKey);
            await claim.CompleteAsync(new OutboxResult.Done(), Ct);
        }

        Assert.Equal("done", await StatusOfIssueAction(issue, 1));
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks where id = @id", new { id }));
        Assert.Equal(before, await Scalar<DateTime>("select updated_at from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Failed_issue_action_skips_nothing_else()
    {
        var first = await InsertIssue(5);
        var second = await InsertIssue(6);
        await _store.EnqueueForIssueAsync(first, [Comment("one"), Comment("two")], Ct);
        await _store.EnqueueForIssueAsync(second, [Comment("three")], Ct);

        await using (var claim = await _store.ClaimNextAsync(Ct))
        {
            Assert.Equal(first, claim!.Action.IssueKey);
            await claim.FailAsync("GitHub refused", null, Ct);
        }

        Assert.Equal("failed", await StatusOfIssueAction(first, 1));
        Assert.Equal("pending", await StatusOfIssueAction(first, 2));
        Assert.Equal("pending", await StatusOfIssueAction(second, 1));
    }
}
