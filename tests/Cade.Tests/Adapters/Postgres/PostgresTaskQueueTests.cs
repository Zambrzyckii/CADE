using System.Globalization;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Dapper;

namespace Cade.Tests.Adapters.Postgres;

[Trait("Category", "Postgres")]
public sealed class PostgresTaskQueueTests : IAsyncLifetime
{
    private const string BaseSha = "0123456789abcdef0123456789abcdef01234567";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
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

    private static TaskSpec SpecOf(string slug, TaskKind kind, string? parent, string[] dependsOn)
    {
        var markdown = string.Join(
            "\n",
            "# Add a sample thing",
            "",
            "## Goal",
            "Do the thing.",
            "",
            "## Acceptance criteria",
            "- It is done.",
            "",
            "## Kind",
            kind.ToString().ToLowerInvariant(),
            parent is null ? "" : $"\n## Parent\n{parent}",
            dependsOn.Length == 0 ? "" : "\n## Depends on\n" + string.Join("\n", dependsOn.Select(d => $"- {d}")),
            "");
        return TaskSpec.Parse(TaskId.Parse(slug), markdown, slug);
    }

    private Task<EnqueueResult> Add(
        string slug, TaskKind kind = TaskKind.Chore, int priority = 0, string[]? dependsOn = null, string? parent = null) =>
        _queue.EnqueueAsync(
            new NewTask(TaskSource.File, slug, SpecOf(slug, kind, parent, dependsOn ?? []), Repository, BranchName.Parse("main"), priority),
            Ct);

    private async Task<Claim> ClaimAsync(string holder = "w1") =>
        await _queue.ClaimAsync(holder, LeaseDuration, Ct) ?? throw new InvalidOperationException("Nothing was claimed.");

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

    private Task<long> TaskCount() => Scalar<long>("select count(*) from tasks");

    private Task<long> ActionCount() => Scalar<long>("select count(*) from outbox_actions");

    private Task<string?> StatusOf(long id) => Scalar<string>("select status from tasks where id = @id", new { id });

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
            Repository, AgentBranch.Parse("agent/sample"), BranchName.Parse("main"), TaskTitle.Parse("Add a sample thing"), "body")));

    private static OwnerCommand AnswerTo(TaskKey task) => new(
        TaskKey: task,
        Attempt: 1,
        CommentId: new CommentId(100),
        Kind: OwnerCommandKind.Answer,
        Text: "Use the second option.",
        CommentedAt: new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Enqueue_twice_creates_one_task()
    {
        var first = await Add("sample");
        var second = await Add("sample");

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.Key, second.Key);
        Assert.Equal(TaskState.Queued, second.State);
        Assert.Equal(1, await TaskCount());
    }

    [Fact]
    public async Task Enqueue_stores_kind_priority_parent_and_dependencies()
    {
        var a = await Add("task-a");
        var b = await Add("task-b", TaskKind.Spec);

        var c = await Add("task-c", TaskKind.Feature, priority: 5, dependsOn: ["task-b"], parent: "task-a");

        Assert.Equal("feature", await Scalar<string>("select kind from tasks where id = @id", new { id = c.Key }));
        Assert.Equal(5, await Scalar<int>("select priority from tasks where id = @id", new { id = c.Key }));
        Assert.Equal(a.Key.Value, await Scalar<long>("select parent_id from tasks where id = @id", new { id = c.Key }));
        Assert.Equal(1, await Scalar<long>("select count(*) from task_dependencies"));
        Assert.Equal(1, await Scalar<long>(
            "select count(*) from task_dependencies where task_id = @c and depends_on_id = @b", new { c = c.Key, b = b.Key }));
    }

    [Fact]
    public async Task Feature_without_a_spec_dependency_is_rejected()
    {
        await Add("task-a");

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => Add("task-c", TaskKind.Feature, dependsOn: ["task-a"]));

        Assert.Contains("must depend on a spec task", error.Message);
        Assert.Equal(1, await TaskCount());
    }

    [Fact]
    public async Task Enqueue_with_an_unknown_dependency_inserts_nothing()
    {
        var error = await Assert.ThrowsAsync<InvalidInputException>(() => Add("task-a", dependsOn: ["ghost"]));

        Assert.Contains("depends on unknown task ghost", error.Message);
        Assert.Equal(0, await TaskCount());
    }

    [Fact]
    public async Task Claim_takes_the_highest_priority_then_the_oldest_task()
    {
        await Add("task-a");
        await Add("task-b");
        await Add("task-c", priority: 5);

        var claimed = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            claimed.Add((await ClaimAsync()).Task.Spec.Id.Value);
        }

        Assert.Equal(["task-c", "task-a", "task-b"], claimed);
    }

    [Fact]
    public async Task Claim_sets_running_attempt_owner_and_lease()
    {
        var added = await Add("sample");

        var claim = await ClaimAsync("w1");

        Assert.Equal(new Lease(added.Key, 1, "w1"), claim.Lease);
        Assert.Equal("running", await StatusOf(added.Key.Value));
        Assert.Equal(1, await Scalar<int>("select attempt from tasks where id = @id", new { id = added.Key }));
        Assert.Equal("w1", await Scalar<string>("select lease_owner from tasks where id = @id", new { id = added.Key }));
        Assert.True(await Scalar<bool>(
            "select lease_expires_at between now() + interval '55 seconds' and now() + interval '65 seconds' from tasks where id = @id",
            new { id = added.Key }));
    }

    [Fact]
    public async Task Claimed_task_reads_back_its_spec()
    {
        await Add("task-a");
        await Add("task-b", TaskKind.Spec);
        var enqueued = SpecOf("task-c", TaskKind.Feature, "task-a", ["task-b"]);
        await _queue.EnqueueAsync(
            new NewTask(TaskSource.File, "task-c", enqueued, Repository, BranchName.Parse("develop"), 9), Ct);
        await Execute("update tasks set status = 'closed' where slug in ('task-a', 'task-b')");
        await Execute("update tasks set merge_state = 'merged' where slug in ('task-a', 'task-b')");

        var claim = await ClaimAsync();

        Assert.Equal(enqueued.Id, claim.Task.Spec.Id);
        Assert.Equal(enqueued.Title, claim.Task.Spec.Title);
        Assert.Equal(TaskKind.Feature, claim.Task.Spec.Kind);
        Assert.Equal(enqueued.Parent, claim.Task.Spec.Parent);
        Assert.Equal(enqueued.DependsOn, claim.Task.Spec.DependsOn);
        Assert.Equal(enqueued.Body, claim.Task.Spec.Body);
        Assert.Equal(Repository, claim.Task.Repository);
        Assert.Equal(BranchName.Parse("develop"), claim.Task.BaseBranch);
    }

    [Fact]
    public async Task Claim_returns_null_when_nothing_is_available()
    {
        await Add("sample");
        await Execute("update tasks set available_at = now() + interval '1 hour'");

        Assert.Null(await _queue.ClaimAsync("w1", LeaseDuration, Ct));
    }

    [Fact]
    public async Task Task_waits_until_its_dependency_is_merged()
    {
        await Add("task-a");
        await Add("task-b", dependsOn: ["task-a"]);
        await Execute("update tasks set status = 'delivered', merge_state = 'open' where slug = 'task-a'");

        Assert.Null(await _queue.ClaimAsync("w1", LeaseDuration, Ct));

        await Execute("update tasks set merge_state = 'merged' where slug = 'task-a'");

        var claim = await ClaimAsync();
        Assert.Equal("task-b", claim.Task.Spec.Id.Value);
    }

    [Theory]
    [InlineData(7, null, HeadSha, "its pull_request_number 7 has no merge_state")]
    [InlineData(7, "open", null, "its pull_request_number 7 has no pushed_sha")]
    [InlineData(null, "open", HeadSha, "its merge_state 'open' has no pull_request_number")]
    public async Task Partial_pull_request_row_is_stored_data(int? number, string? mergeState, string? pushed, string reason)
    {
        await Add("sample");
        await Execute(
            """
            update tasks
            set pull_request_number = @number, pull_request_url = @url, merge_state = @mergeState, pushed_sha = @pushed
            """,
            new { number, url = number is null ? null : $"https://example.invalid/pr/{number}", mergeState, pushed });

        var error = await Assert.ThrowsAsync<StoredDataException>(() => _queue.ClaimAsync("w1", LeaseDuration, Ct));

        Assert.Equal("tasks", error.Table);
        Assert.Equal("sample", error.Key);
        Assert.Equal($"The tasks row sample cannot be read, {reason}.", error.Message);
    }

    [Fact]
    public async Task Pushed_commit_without_a_pull_request_starts_fresh()
    {
        await Add("sample");
        await Execute("update tasks set pushed_sha = @pushed", new { pushed = HeadSha });

        var claim = await ClaimAsync();

        Assert.IsType<AttemptStart.Fresh>(claim.Task.Start);
    }

    [Fact]
    public async Task Concurrent_claims_never_return_the_same_task()
    {
        for (var i = 0; i < 20; i++)
        {
            await Add($"task-{i}");
        }

        var claims = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => _queue.ClaimAsync($"w{i}", LeaseDuration, Ct)));

        Assert.All(claims, Assert.NotNull);
        Assert.Equal(20, claims.Select(c => c!.Task.Key).Distinct().Count());
    }

    [Fact]
    public async Task Renew_extends_the_lease()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        await Execute("update tasks set lease_expires_at = now() + interval '1 second'");

        await _queue.RenewAsync(claim.Lease, LeaseDuration, Ct);

        Assert.True(await Scalar<bool>("select lease_expires_at > now() + interval '55 seconds' from tasks"));
    }

    [Fact]
    public async Task Renew_after_a_transition_between_leased_states_succeeds()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.Verifying, null, [], Ct);

        await _queue.RenewAsync(claim.Lease, LeaseDuration, Ct);

        Assert.Equal("verifying", await StatusOf(claim.Lease.TaskKey.Value));
    }

    [Fact]
    public async Task Renew_after_another_claim_throws_lease_lost()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        await Execute("update tasks set attempt = attempt + 1");

        var error = await Assert.ThrowsAsync<LeaseLostException>(() => _queue.RenewAsync(claim.Lease, LeaseDuration, Ct));

        Assert.Equal(claim.Lease, error.Lease);
    }

    [Fact]
    public async Task Transition_rejects_a_pair_outside_the_table()
    {
        await Add("sample");
        var claim = await ClaimAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.Delivered, null, [], Ct));

        Assert.Equal("running", await StatusOf(claim.Lease.TaskKey.Value));
    }

    [Fact]
    public async Task Transition_by_another_owner_throws_lease_lost_and_writes_no_action()
    {
        await Add("sample");
        var claim = await ClaimAsync("w1");
        var stranger = claim.Lease with { Holder = "w2" };

        await Assert.ThrowsAsync<LeaseLostException>(
            () => _queue.TransitionAsync(stranger, TaskState.Running, TaskState.Verifying, null, [PushAction()], Ct));

        Assert.Equal("running", await StatusOf(claim.Lease.TaskKey.Value));
        Assert.Equal("w1", await Scalar<string>("select lease_owner from tasks"));
        Assert.Equal(0, await ActionCount());
    }

    [Fact]
    public async Task Transition_to_a_state_without_a_lease_clears_it()
    {
        await Add("sample");
        var claim = await ClaimAsync();

        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.NeedsHuman, "x", [], Ct);

        Assert.Equal("needs_human", await StatusOf(claim.Lease.TaskKey.Value));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
        Assert.Null(await Scalar<DateTime?>("select lease_expires_at from tasks"));
        Assert.Equal("x", await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Transition_between_leased_states_keeps_the_lease()
    {
        await Add("sample");
        var claim = await ClaimAsync();

        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.Verifying, null, [], Ct);

        Assert.Equal("w1", await Scalar<string>("select lease_owner from tasks"));
        Assert.NotNull(await Scalar<DateTime?>("select lease_expires_at from tasks"));
    }

    [Fact]
    public async Task Transition_writes_its_actions_in_order()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        await Execute("update tasks set status = 'gated'");

        await _queue.TransitionAsync(claim.Lease, TaskState.Gated, TaskState.Delivering, null, [PushAction(), PullRequestAction()], Ct);

        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        var rows = (await connection.QueryAsync<ActionRow>(
            "select seq, type, idempotency_key, payload ->> 'workspace' as workspace from outbox_actions order by seq")).ToList();
        var id = claim.Lease.TaskKey.Value.ToString(CultureInfo.InvariantCulture);
        Assert.Equal([1, 2], rows.Select(r => r.Seq));
        Assert.Equal(["push_branch", "open_pull_request"], rows.Select(r => r.Type));
        Assert.Equal([$"task/{id}/attempt/1/push_branch", $"task/{id}/attempt/1/open_pull_request"], rows.Select(r => r.IdempotencyKey));
        Assert.Equal("/data/workspaces/sample", rows[0].Workspace);
    }

    [Fact]
    public async Task Same_action_twice_is_written_once()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.Verifying, null, [PushAction()], Ct);

        await _queue.TransitionAsync(claim.Lease, TaskState.Verifying, TaskState.Reviewing, null, [PushAction()], Ct);

        Assert.Equal(1, await ActionCount());
    }

    [Fact]
    public async Task Failed_transition_leaves_neither_state_nor_actions()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        var broken = new NewOutboxAction(OutboxActionType.PushBranch, new object());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.Verifying, null, [PushAction(), broken], Ct));

        Assert.Equal("running", await StatusOf(claim.Lease.TaskKey.Value));
        Assert.Equal(0, await ActionCount());
    }

    [Fact]
    public async Task Requeue_below_the_limit_queues_with_a_delay()
    {
        await Add("sample");
        var claim = await ClaimAsync();

        var state = await _queue.RequeueAsync(
            claim.Lease, TaskState.Running, "worker stopped", TimeSpan.FromSeconds(60), spendsAttempt: true, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await StatusOf(claim.Lease.TaskKey.Value));
        Assert.True(await Scalar<bool>("select available_at > now() + interval '55 seconds' from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
        Assert.Equal("worker stopped", await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Requeue_at_the_limit_goes_to_needs_human()
    {
        await Add("sample");
        var claim = await ClaimAsync();
        await Execute("update tasks set max_attempt = 1");

        var state = await _queue.RequeueAsync(
            claim.Lease, TaskState.Running, "worker stopped", TimeSpan.Zero, spendsAttempt: true, Ct);

        Assert.Equal(TaskState.NeedsHuman, state);
        Assert.EndsWith(", no attempts left", await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Requeue_without_spending_keeps_the_attempt_budget()
    {
        await Add("sample");
        var claim = await ClaimAsync();

        var state = await _queue.RequeueAsync(
            claim.Lease, TaskState.Running, "retry later", TimeSpan.FromSeconds(60), spendsAttempt: false, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(3, await Scalar<int>("select max_attempt - attempt from tasks"));
        Assert.True(await Scalar<bool>("select available_at > now() + interval '55 seconds' from tasks"));
        Assert.Equal("retry later", await Scalar<string>("select status_reason from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
    }

    [Fact]
    public async Task Stopped_attempt_is_queued_without_spending_an_attempt()
    {
        await Add("sample");
        var claim = await ClaimAsync();

        var state = await _queue.RequeueAsync(
            claim.Lease, TaskState.Running, "attempt cancelled", TimeSpan.Zero, spendsAttempt: false, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal("queued", await StatusOf(claim.Lease.TaskKey.Value));
        Assert.Equal("attempt cancelled", await Scalar<string>("select status_reason from tasks"));
        Assert.Equal(1, await Scalar<int>("select attempt from tasks"));
        Assert.Equal(4, await Scalar<int>("select max_attempt from tasks"));
        Assert.True(await Scalar<bool>("select available_at <= now() from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
        Assert.Null(await Scalar<DateTime?>("select lease_expires_at from tasks"));
    }

    [Fact]
    public async Task Stop_on_the_last_attempt_still_queues()
    {
        await Add("sample");
        await Execute("update tasks set max_attempt = 1");
        var claim = await ClaimAsync();

        var state = await _queue.RequeueAsync(
            claim.Lease, TaskState.Running, "attempt cancelled", TimeSpan.Zero, spendsAttempt: false, Ct);

        Assert.Equal(TaskState.Queued, state);
        Assert.Equal(2, await Scalar<int>("select max_attempt from tasks"));
        Assert.Equal("attempt cancelled", await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Stopped_requeue_with_a_lost_lease_throws()
    {
        await Add("sample");
        var claim = await ClaimAsync("w1");
        var stranger = claim.Lease with { Holder = "w2" };

        await Assert.ThrowsAsync<LeaseLostException>(
            () => _queue.RequeueAsync(
                stranger, TaskState.Running, "attempt cancelled", TimeSpan.Zero, spendsAttempt: false, Ct));

        Assert.Equal("running", await StatusOf(claim.Lease.TaskKey.Value));
        Assert.Equal("w1", await Scalar<string>("select lease_owner from tasks"));
        Assert.Equal(3, await Scalar<int>("select max_attempt from tasks"));
    }

    [Fact]
    public async Task Expired_lease_returns_the_task_to_queued()
    {
        var added = await Add("sample");
        await ClaimAsync();
        await Execute("update tasks set lease_expires_at = now() - interval '1 second'");

        var reaped = await _queue.ReapAsync(Ct);

        Assert.Equal([new ReapedTask(added.Key, TaskState.Queued)], reaped);
        Assert.Equal(1, await Scalar<int>("select attempt from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
        Assert.Null(await Scalar<DateTime?>("select lease_expires_at from tasks"));
        Assert.Equal("lease expired", await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Expired_lease_at_the_limit_goes_to_needs_human()
    {
        var added = await Add("sample");
        await ClaimAsync();
        await Execute("update tasks set lease_expires_at = now() - interval '1 second', max_attempt = 1");

        var reaped = await _queue.ReapAsync(Ct);

        Assert.Equal([new ReapedTask(added.Key, TaskState.NeedsHuman)], reaped);
        Assert.Equal("lease expired, no attempts left", await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Reaper_leaves_live_leases_alone()
    {
        await Add("sample");
        await ClaimAsync();

        var reaped = await _queue.ReapAsync(Ct);

        Assert.Empty(reaped);
        Assert.Equal("running", await Scalar<string>("select status from tasks"));
        Assert.Equal("w1", await Scalar<string>("select lease_owner from tasks"));
    }

    [Fact]
    public async Task Retry_requeues_needs_human_with_three_more_attempts()
    {
        await Add("sample");
        await Execute("update tasks set status = 'needs_human', attempt = 3, status_reason = 'agent failed'");

        var result = await _queue.RetryAsync(TaskId.Parse("sample"), Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Queued), result);
        Assert.Equal(6, await Scalar<int>("select max_attempt from tasks"));
        Assert.Null(await Scalar<string>("select status_reason from tasks"));
        Assert.Equal("queued", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Retry_of_a_task_in_another_state_changes_nothing()
    {
        await Add("sample");

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Queued), await _queue.RetryAsync(TaskId.Parse("sample"), Ct));
        Assert.Equal(new TransitionResult.Missing(), await _queue.RetryAsync(TaskId.Parse("ghost"), Ct));
        Assert.Equal(3, await Scalar<int>("select max_attempt from tasks"));
    }

    [Fact]
    public async Task Close_applied()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'needs_human'");

        var result = await _queue.CloseAsync(added.Key, Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Closed), result);
        Assert.Equal("closed", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Close_already_there()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'closed'");

        Assert.Equal(new TransitionResult.AlreadyThere(TaskState.Closed), await _queue.CloseAsync(added.Key, Ct));
    }

    [Fact]
    public async Task Close_not_applicable()
    {
        var added = await Add("sample");
        await ClaimAsync();

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Running), await _queue.CloseAsync(added.Key, Ct));
        Assert.Equal("running", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Close_missing()
    {
        var added = await Add("sample");

        Assert.Equal(new TransitionResult.Missing(), await _queue.CloseAsync(new TaskKey(added.Key.Value + 1), Ct));
    }

    [Fact]
    public async Task Retry_applied()
    {
        await Add("sample");
        await Execute("update tasks set status = 'needs_human'");

        Assert.Equal(
            new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Queued),
            await _queue.RetryAsync(TaskId.Parse("sample"), Ct));
    }

    [Fact]
    public async Task Retry_not_applicable()
    {
        await Add("sample");
        await ClaimAsync();

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Running), await _queue.RetryAsync(TaskId.Parse("sample"), Ct));
        Assert.Equal("running", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Retry_missing()
    {
        await Add("sample");

        Assert.Equal(new TransitionResult.Missing(), await _queue.RetryAsync(TaskId.Parse("ghost"), Ct));
    }

    [Fact]
    public async Task Command_applied()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'awaiting_answer', attempt = 1");

        var result = await _queue.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.AwaitingAnswer, To: TaskState.Queued), result);
        Assert.Equal("queued", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Command_already_there()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'awaiting_answer', attempt = 1");
        await _queue.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        var result = await _queue.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.AlreadyThere(TaskState.Queued), result);
        Assert.Equal(1, await Scalar<int>("select count(*) from owner_commands"));
    }

    [Fact]
    public async Task Command_not_applicable()
    {
        var added = await Add("sample");
        await Execute("update tasks set status = 'needs_human', attempt = 1");

        var result = await _queue.ApplyCommandAsync(AnswerTo(added.Key), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.NeedsHuman), result);
        Assert.Equal(0, await Scalar<int>("select count(*) from owner_commands"));
        Assert.Equal("needs_human", await Scalar<string>("select status from tasks"));
    }

    [Fact]
    public async Task Every_state_name_is_accepted_by_the_database()
    {
        await Add("sample");

        foreach (var state in Enum.GetValues<TaskState>())
        {
            await Execute("update tasks set status = @status", new { status = TaskStateNames.Name(state) });
            Assert.Equal(state, await _queue.StateOfAsync(TaskId.Parse("sample"), Ct));
        }
    }

    private sealed class ActionRow
    {
        public int Seq { get; set; }

        public string Type { get; set; } = "";

        public string IdempotencyKey { get; set; } = "";

        public string? Workspace { get; set; }
    }
}
