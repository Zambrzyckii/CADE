using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Delivery.PullRequests;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Queue;
using Cade.Application.Queue.Recovery;
using Cade.Application.Telemetry;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Runs;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Dapper;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Application.Outbox.Dispatch;

[Trait("Category", "Postgres")]
public sealed class OutboxDispatcherTests : IAsyncLifetime
{
    private const string BaseSha = "0123456789abcdef0123456789abcdef01234567";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string GitHubToken = "test-github-token";
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly PullRequestRef SeventhPullRequest = new(7, new Uri("https://example.invalid/pr/7"));
    private static readonly SecretStore Secrets = new(new SecretSet(
        [new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-claude-token"), new Secret(GitHubSecretKeys.Token, GitHubToken)]));

    private readonly RecordingWorkspaceStore _workspaces = new();
    private readonly CapturingLogger _logger = new();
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

    private static NewOutboxAction PushAction(string workspace = "/data/workspaces/sample") => new(
        OutboxActionType.PushBranch,
        new PushBranchPayload(
            Repository: Repository,
            Workspace: WorkspaceLocation.Parse(workspace),
            Branch: AgentBranch.Parse("agent/sample"),
            BaseCommit: CommitId.Parse(BaseSha),
            Commit: CommitId.Parse(HeadSha),
            Mode: PushMode.Force));

    private static NewOutboxAction PullRequestAction() => new(
        OutboxActionType.OpenPullRequest,
        new OpenPullRequestPayload(new PullRequestDraft(
            Repository, AgentBranch.Parse("agent/sample"), BranchName.Parse("main"), TaskTitle.Parse("Add a sample thing"),
            "body")));

    private static NewOutboxAction UpdateOnlyPullRequestAction() => new(
        OutboxActionType.OpenPullRequest,
        new UpdatePullRequestPayload(
            new PullRequestDraft(
                Repository, AgentBranch.Parse("agent/sample"), BranchName.Parse("main"), TaskTitle.Parse("Add a sample thing"),
                "body"),
            7));

    private static FakeHandler Succeeding(OutboxActionType type, OutboxResult? result = null) =>
        new(type, (_, _) => Task.FromResult(result ?? new OutboxResult.Done()));

    private static FakeHandler Failing(OutboxActionType type, string message) =>
        new(type, (_, _) => Task.FromException<OutboxResult>(new InvalidOperationException(message)));

    private OutboxDispatcher DispatcherWith(params IOutboxHandler[] handlers) =>
        new(_store, handlers, Secrets, _workspaces, _logger);

    private async Task<long> TaskAtAsync(string slug, TaskState final, params NewOutboxAction[] actions)
    {
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, slug, TaskSpec.Parse(TaskId.Parse(slug), TaskFile, slug), Repository, BranchName.Parse("main"),
                0),
            Ct);
        var claim = await _queue.ClaimAsync("w1", TimeSpan.FromSeconds(60), Ct)
            ?? throw new InvalidOperationException("Nothing was claimed.");
        if (final == TaskState.NeedsHuman)
        {
            await _queue.TransitionAsync(claim.Lease, TaskState.Running, TaskState.NeedsHuman, "stopped", actions, Ct);
            return enqueued.Key.Value;
        }

        var path = new[] { TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Gated, TaskState.Delivering };
        var target = Array.IndexOf(path, final);
        for (var i = 0; i < target; i++)
        {
            await _queue.TransitionAsync(claim.Lease, path[i], path[i + 1], null, i + 1 == target ? actions : [], Ct);
        }

        return enqueued.Key.Value;
    }

    private Task<long> DeliveringTaskAsync(params NewOutboxAction[] actions) =>
        TaskAtAsync("sample", TaskState.Delivering, actions);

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

    private Task<string?> ActionStatus(int seq) =>
        Scalar<string>("select status from outbox_actions where seq = @seq", new { seq });

    private Task<string?> TaskStatus() => Scalar<string>("select status from tasks");

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not hold within 5 seconds.");
            await Task.Delay(10, Ct);
        }
    }

    [Fact]
    public async Task Pending_action_runs_once_and_is_marked_done()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        var push = Succeeding(OutboxActionType.PushBranch);
        var pullRequest = Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest));

        var ran = await DispatcherWith(push, pullRequest).DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal(1, push.Calls);
        Assert.Equal(0, pullRequest.Calls);
        Assert.Equal("done", await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions where seq = 1"));
        Assert.Equal("pending", await ActionStatus(2));
        Assert.Equal("delivering", await TaskStatus());
    }

    [Fact]
    public async Task Later_action_waits_for_the_earlier_one()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        await Execute("update outbox_actions set available_at = now() + interval '1 hour' where seq = 1");
        var pullRequest = Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest));

        var ran = await DispatcherWith(Succeeding(OutboxActionType.PushBranch), pullRequest).DispatchOnceAsync(Ct);

        Assert.False(ran);
        Assert.Equal(0, pullRequest.Calls);
    }

    [Fact]
    public async Task Update_only_completion_leaves_a_closed_merge_state_closed()
    {
        await DeliveringTaskAsync(UpdateOnlyPullRequestAction());
        await Execute("update tasks set pull_request_number = 7, pull_request_url = 'https://example.invalid/pr/7', merge_state = 'closed'");
        var dispatcher = DispatcherWith(
            Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest)));

        await dispatcher.DispatchOnceAsync(Ct);

        Assert.Equal("delivered", await TaskStatus());
        Assert.Equal("closed", await Scalar<string>("select merge_state from tasks"));
        Assert.Equal(7, await Scalar<int>("select pull_request_number from tasks"));
    }

    [Fact]
    public async Task Plain_completion_after_a_close_sets_the_merge_state_back_to_open()
    {
        await DeliveringTaskAsync(PullRequestAction());
        await Execute("update tasks set merge_state = 'closed'");
        var dispatcher = DispatcherWith(
            Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest)));

        await dispatcher.DispatchOnceAsync(Ct);

        Assert.Equal("open", await Scalar<string>("select merge_state from tasks"));
    }

    [Fact]
    public async Task Last_action_moves_the_task_to_delivered_and_records_the_pull_request()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        var dispatcher = DispatcherWith(
            Succeeding(OutboxActionType.PushBranch),
            Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest)));

        await dispatcher.DispatchOnceAsync(Ct);
        Assert.Equal("delivering", await TaskStatus());
        await dispatcher.DispatchOnceAsync(Ct);

        Assert.Equal("delivered", await TaskStatus());
        Assert.Equal(7, await Scalar<int>("select pull_request_number from tasks"));
        Assert.Equal("https://example.invalid/pr/7", await Scalar<string>("select pull_request_url from tasks"));
        Assert.Equal("open", await Scalar<string>("select merge_state from tasks"));
        Assert.Equal(HeadSha, await Scalar<string>("select pushed_sha from tasks"));
        Assert.Null(await Scalar<string>("select lease_owner from tasks"));
    }

    [Fact]
    public async Task Completed_action_of_an_older_attempt_leaves_the_task_columns_alone()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        var push = new FakeHandler(
            OutboxActionType.PushBranch,
            async (_, _) =>
            {
                await Execute("update tasks set attempt = attempt + 1");
                return new OutboxResult.Done();
            });
        var pullRequest = new FakeHandler(
            OutboxActionType.OpenPullRequest,
            (_, _) => Task.FromResult<OutboxResult>(new OutboxResult.PullRequestOpened(SeventhPullRequest)));
        var dispatcher = DispatcherWith(push, pullRequest);

        await dispatcher.DispatchOnceAsync(Ct);
        await dispatcher.DispatchOnceAsync(Ct);

        Assert.Equal("done", await ActionStatus(1));
        Assert.Equal("done", await ActionStatus(2));
        Assert.Null(await Scalar<string>("select pushed_sha from tasks"));
        Assert.Null(await Scalar<int?>("select pull_request_number from tasks"));
        Assert.Null(await Scalar<string>("select merge_state from tasks"));
        Assert.Equal("delivering", await TaskStatus());
    }

    [Fact]
    public async Task Delivered_task_releases_its_git_directory()
    {
        await DeliveringTaskAsync(PushAction("/data/workspaces/sample-run"), PullRequestAction());
        var dispatcher = DispatcherWith(
            Succeeding(OutboxActionType.PushBranch),
            Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest)));

        await dispatcher.DispatchOnceAsync(Ct);
        Assert.Empty(_workspaces.Released);
        await dispatcher.DispatchOnceAsync(Ct);

        Assert.Equal(["/data/workspaces/sample-run"], _workspaces.Released.Select(w => w.Location.Value));
    }

    [Fact]
    public async Task Failed_action_is_retried_after_a_backoff()
    {
        await DeliveringTaskAsync(PushAction());

        var ran = await DispatcherWith(Failing(OutboxActionType.PushBranch, "GitHub is down")).DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal("pending", await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions"));
        Assert.True(await Scalar<bool>("select available_at > now() + interval '5 seconds' from outbox_actions"));
        Assert.Equal("GitHub is down", await Scalar<string>("select last_error from outbox_actions"));
        Assert.Equal("delivering", await TaskStatus());
    }

    [Fact]
    public async Task Unreadable_secrets_retry_the_action()
    {
        await DeliveringTaskAsync(PushAction());
        var handler = Succeeding(OutboxActionType.PushBranch);
        var dispatcher = new OutboxDispatcher(_store, [handler], new UnreadableSecretStore(), _workspaces, _logger);

        var ran = await dispatcher.DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal(0, handler.Calls);
        Assert.Equal("pending", await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions"));
        Assert.True(await Scalar<bool>("select available_at > now() + interval '5 seconds' from outbox_actions"));
        Assert.Equal("secrets file is gone", await Scalar<string>("select last_error from outbox_actions"));
        Assert.Equal("delivering", await TaskStatus());
        Assert.Contains(
            _logger.Messages,
            message => message.EndsWith(" failed on attempt 1: secrets file is gone", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Action_failing_five_times_fails_the_task_and_skips_the_rest()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        await Execute("update outbox_actions set attempts = 4 where seq = 1");

        await DispatcherWith(Failing(OutboxActionType.PushBranch, "GitHub is down")).DispatchOnceAsync(Ct);

        Assert.Equal("failed", await ActionStatus(1));
        Assert.Equal(5, await Scalar<int>("select attempts from outbox_actions where seq = 1"));
        Assert.Equal("skipped", await ActionStatus(2));
        Assert.Equal("needs_human", await TaskStatus());
        Assert.Equal(
            "outbox action push_branch failed: GitHub is down",
            await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Action_without_a_handler_fails_at_once()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());

        var ran = await DispatcherWith().DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal("failed", await ActionStatus(1));
        Assert.Equal("no handler for push_branch", await Scalar<string>("select last_error from outbox_actions where seq = 1"));
        Assert.Equal("skipped", await ActionStatus(2));
        Assert.Equal("needs_human", await TaskStatus());
    }

    [Fact]
    public async Task Error_text_never_contains_a_token()
    {
        await DeliveringTaskAsync(PushAction());

        await DispatcherWith(Failing(OutboxActionType.PushBranch, $"bad {GitHubToken}")).DispatchOnceAsync(Ct);

        var error = await Scalar<string>("select last_error from outbox_actions");
        Assert.Contains("***", error);
        Assert.DoesNotContain(GitHubToken, error);
        Assert.NotEmpty(_logger.Messages);
        Assert.DoesNotContain(_logger.Messages, message => message.Contains(GitHubToken, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Side_effect_before_a_crash_is_not_repeated()
    {
        await DeliveringTaskAsync(PullRequestAction());
        var host = new FakeRepositoryHost("unused");
        var real = new OpenPullRequestHandler(new PullRequestPublisher(host));
        var crashed = false;
        var handler = new FakeHandler(OutboxActionType.OpenPullRequest, async (action, ct) =>
        {
            var result = await real.ExecuteAsync(action, Secrets.Read(), ct);
            if (!crashed)
            {
                crashed = true;
                throw new InvalidOperationException("the worker crashed");
            }

            return result;
        });
        var dispatcher = DispatcherWith(handler);

        await dispatcher.DispatchOnceAsync(Ct);
        Assert.Equal("pending", await ActionStatus(1));
        await Execute("update outbox_actions set available_at = now()");
        await dispatcher.DispatchOnceAsync(Ct);

        Assert.Equal("done", await ActionStatus(1));
        Assert.Single(host.Created);
        Assert.Equal("delivered", await TaskStatus());
    }

    [Fact]
    public async Task Two_dispatchers_never_run_the_same_action()
    {
        await DeliveringTaskAsync(PushAction());
        var release = new TaskCompletionSource<OutboxResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new FakeHandler(OutboxActionType.PushBranch, (_, _) => release.Task);

        var first = DispatcherWith(handler).DispatchOnceAsync(Ct);
        await WaitUntil(() => handler.Calls == 1);
        var secondRan = await DispatcherWith(handler).DispatchOnceAsync(Ct);
        release.SetResult(new OutboxResult.Done());

        Assert.False(secondRan);
        Assert.True(await first);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Cancelled_dispatch_counts_no_attempt()
    {
        await DeliveringTaskAsync(PushAction());
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var handler = new FakeHandler(OutboxActionType.PushBranch, async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new OutboxResult.Done();
        });

        var dispatch = DispatcherWith(handler).DispatchOnceAsync(cancellation.Token);
        await WaitUntil(() => handler.Calls == 1);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatch);
        Assert.Equal("pending", await ActionStatus(1));
        Assert.Equal(0, await Scalar<int>("select attempts from outbox_actions"));
        Assert.Null(await Scalar<string>("select last_error from outbox_actions"));
    }

    [Fact]
    public async Task Undecodable_payload_fails_the_action_at_once()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        await Execute("update outbox_actions set payload = jsonb_set(payload, '{branch}', '\"main\"') where seq = 1");

        var ran = await DispatcherWith(Succeeding(OutboxActionType.PushBranch)).DispatchOnceAsync(Ct);

        Assert.False(ran);
        Assert.Equal("failed", await ActionStatus(1));
        Assert.StartsWith(
            "could not read the payload: ", await Scalar<string>("select last_error from outbox_actions where seq = 1"));
        Assert.Equal("skipped", await ActionStatus(2));
        Assert.Equal("needs_human", await TaskStatus());
        Assert.StartsWith(
            "outbox action push_branch failed: could not read the payload: ",
            await Scalar<string>("select status_reason from tasks"));
    }

    [Fact]
    public async Task Refused_action_fails_without_a_retry()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        var refusing = new FakeHandler(
            OutboxActionType.PushBranch,
            (_, _) => Task.FromException<OutboxResult>(new OutboxRefusedException("Comment refused, it has 9 bytes.")));

        var ran = await DispatcherWith(refusing).DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal(1, refusing.Calls);
        Assert.Equal("failed", await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions where seq = 1"));
        Assert.Equal(
            "Comment refused, it has 9 bytes.", await Scalar<string>("select last_error from outbox_actions where seq = 1"));
        Assert.Equal("skipped", await ActionStatus(2));
        Assert.Equal("needs_human", await TaskStatus());
    }

    [Fact]
    public async Task State_changed_handler_failure_fails_without_retry()
    {
        await DeliveringTaskAsync(PushAction(), PullRequestAction());
        var moved = new FakeHandler(
            OutboxActionType.PushBranch,
            (_, _) => Task.FromException<OutboxResult>(
                new StateChangedException($"Branch 'agent/sample' is not at commit '{HeadSha}'.")));

        var ran = await DispatcherWith(moved).DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal(1, moved.Calls);
        Assert.Equal("failed", await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions where seq = 1"));
        Assert.Equal(
            $"Branch 'agent/sample' is not at commit '{HeadSha}'.",
            await Scalar<string>("select last_error from outbox_actions where seq = 1"));
        Assert.Equal("skipped", await ActionStatus(2));
        Assert.Equal("needs_human", await TaskStatus());
        Assert.Contains(_logger.Messages, message => message.Contains(" refused: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rejected_forced_push_fails_without_retry()
    {
        using var source = TempRepo.Create();
        using var remote = TempRepo.Create(bare: true);
        using var data = new TempDir();
        var git = new LibGit2WorkspaceGit(TestStorage.Under(data.Path));
        var workspace = TestStorage.CreateWorkspace(data.Path, source.Path);
        File.WriteAllText(Path.Combine(workspace.Location.Value, "a.txt"), "changed");
        var author = new CommitAuthor(Name: "Owner", Email: "owner@example.invalid");
        var commit = git.CommitChanges(workspace, TaskTitle.Parse("Add a file"), author, DateTimeOffset.UnixEpoch)
            ?? throw new InvalidOperationException("Nothing was committed.");
        var lockFile = Path.Combine(remote.Path, "refs", "heads", "agent", "t1.lock");
        Directory.CreateDirectory(Path.GetDirectoryName(lockFile)!);
        File.WriteAllText(lockFile, "");
        var forcedPush = new NewOutboxAction(
            OutboxActionType.PushBranch,
            new PushBranchPayload(
                Repository: Repository,
                Workspace: workspace.Location,
                Branch: workspace.Branch,
                BaseCommit: workspace.BaseCommit,
                Commit: commit,
                Mode: PushMode.Force));
        await DeliveringTaskAsync(forcedPush, PullRequestAction());
        var push = new PushBranchHandler(git, new FakeRepositoryHost(remote.Path));

        var ran = await DispatcherWith(push).DispatchOnceAsync(Ct);

        Assert.True(ran);
        Assert.Equal("failed", await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions where seq = 1"));
        Assert.StartsWith(
            "The remote rejected the push (", await Scalar<string>("select last_error from outbox_actions where seq = 1"));
        Assert.Equal("skipped", await ActionStatus(2));
        Assert.Equal("needs_human", await TaskStatus());
        using var remoteRepo = new LibGit2Sharp.Repository(remote.Path);
        Assert.Null(remoteRepo.Refs["refs/heads/agent/t1"]);
    }

    [Theory]
    [InlineData(nameof(TransientException), "pending", "delivering")]
    [InlineData(nameof(StateChangedException), "failed", "needs_human")]
    [InlineData(nameof(UnavailableException), "failed", "needs_human")]
    [InlineData(nameof(StoredDataException), "failed", "needs_human")]
    public async Task Handler_failure_takes_its_category_path(string category, string actionStatus, string taskStatus)
    {
        await DeliveringTaskAsync(PushAction());
        var failure = EnvironmentFailure(category);

        await DispatcherWith(new FakeHandler(OutboxActionType.PushBranch, (_, _) => Task.FromException<OutboxResult>(failure)))
            .DispatchOnceAsync(Ct);

        Assert.Equal(actionStatus, await ActionStatus(1));
        Assert.Equal(1, await Scalar<int>("select attempts from outbox_actions"));
        Assert.Equal(failure.Message, await Scalar<string>("select last_error from outbox_actions"));
        Assert.Equal(taskStatus, await TaskStatus());
    }

    [Fact]
    public async Task Comment_id_is_stored_in_the_result()
    {
        var comment = new NewOutboxAction(
            OutboxActionType.PostComment,
            new PostCommentPayload(Repository, IssueTarget.Issue(5), "Hello"));
        await DeliveringTaskAsync(comment);
        var host = new FakeRepositoryHost("unused");
        var handler = new PostCommentHandler(host, new IssueTargetResolver(host));

        await DispatcherWith(handler).DispatchOnceAsync(Ct);

        Assert.Equal("done", await ActionStatus(1));
        Assert.Equal("1", await Scalar<string>("select result->>'commentId' from outbox_actions"));
        Assert.Equal("delivered", await TaskStatus());
    }

    [Fact]
    public async Task Outbox_result_cases_complete_the_claim()
    {
        var comment = new NewOutboxAction(
            OutboxActionType.PostComment,
            new PostCommentPayload(Repository, IssueTarget.Issue(5), "Hello"));
        await DeliveringTaskAsync(PushAction(), PullRequestAction(), comment);
        var dispatcher = DispatcherWith(
            Succeeding(OutboxActionType.PushBranch, new OutboxResult.Done()),
            Succeeding(OutboxActionType.OpenPullRequest, new OutboxResult.PullRequestOpened(SeventhPullRequest)),
            Succeeding(OutboxActionType.PostComment, new OutboxResult.CommentPosted(11)));

        await dispatcher.DispatchOnceAsync(Ct);
        await dispatcher.DispatchOnceAsync(Ct);
        await dispatcher.DispatchOnceAsync(Ct);

        const string sameResult = "select result = @expected::jsonb from outbox_actions where seq = @seq";
        Assert.True(await Scalar<bool>(sameResult, new { expected = "{}", seq = 1 }));
        Assert.True(await Scalar<bool>(
            sameResult, new { expected = """{"pullRequest":{"number":7,"url":"https://example.invalid/pr/7"}}""", seq = 2 }));
        Assert.True(await Scalar<bool>(sameResult, new { expected = """{"commentId":11}""", seq = 3 }));
        Assert.Equal(HeadSha, await Scalar<string>("select pushed_sha from tasks"));
        Assert.Equal(7, await Scalar<int>("select pull_request_number from tasks"));
        Assert.Equal("delivered", await TaskStatus());
    }

    [Fact]
    public async Task Workspaces_in_use_are_those_of_delivering_and_needs_human_tasks()
    {
        await TaskAtAsync("task-a", TaskState.Delivering, PushAction("/data/workspaces/a"));
        await TaskAtAsync("task-b", TaskState.NeedsHuman, PushAction("/data/workspaces/b"));
        await TaskAtAsync("task-c", TaskState.Verifying, PushAction("/data/workspaces/c"));

        var inUse = await _store.WorkspacesInUseAsync(Ct);

        Assert.Equal(["/data/workspaces/a", "/data/workspaces/b"], inUse.Select(w => w.Value).Order());
    }

    [Theory]
    [InlineData("00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01", true)]
    [InlineData("not-a-trace", false)]
    public async Task Delivery_continues_a_readable_trace_and_survives_another(string stored, bool continued)
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == Spans.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        await DeliveringTaskAsync(PushAction());
        await Execute("update outbox_actions set traceparent = @stored", new { stored });
        ActivityTraceId? seen = null;
        var push = new FakeHandler(OutboxActionType.PushBranch, (_, _) =>
        {
            seen = Activity.Current?.TraceId;
            return Task.FromResult<OutboxResult>(new OutboxResult.Done());
        });

        await DispatcherWith(push).DispatchOnceAsync(Ct);

        Assert.Equal("done", await ActionStatus(1));
        Assert.NotNull(seen);
        Assert.Equal(continued, seen.Value.ToHexString() == "0af7651916cd43dd8448eb211c80319c");
    }

    private static EnvironmentException EnvironmentFailure(string category) => category switch
    {
        nameof(TransientException) => new TransientException("GitHub answered 503"),
        nameof(StateChangedException) => new StateChangedException("pull request #7 was closed"),
        nameof(UnavailableException) => new UnavailableException("the GitHub token was refused"),
        nameof(StoredDataException) => new StoredDataException("outbox_actions", "1", "its payload is unknown"),
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
    };

    private sealed class SecretStore(SecretSet secrets) : ISecretStore
    {
        public SecretSet Read() => secrets;

        public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
        {
            loaded = secrets;
            failure = null;
            return true;
        }
    }

    private sealed class UnreadableSecretStore : ISecretStore
    {
        public SecretSet Read() => throw new IOException("secrets file is gone");

        public bool TryRead([NotNullWhen(true)] out SecretSet? loaded, [NotNullWhen(false)] out string? failure)
        {
            loaded = null;
            failure = "secrets file is gone";
            return false;
        }
    }

    private sealed class FakeHandler(
        OutboxActionType type, Func<OutboxAction, CancellationToken, Task<OutboxResult>> run) : IOutboxHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public OutboxActionType Type => type;

        public Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            return run(action, ct);
        }
    }

    private sealed class RecordingWorkspaceStore : IWorkspaceStore
    {
        private readonly List<Workspace> _released = [];

        public IReadOnlyList<Workspace> Released => _released;

        public void DeleteGitDirectory(Workspace workspace) => _released.Add(workspace);

        public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) => throw new NotSupportedException();

        public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct) =>
            throw new NotSupportedException();

        public ArchiveResult Archive(Workspace workspace) => throw new NotSupportedException();

        public void DeleteWorkspace(Workspace workspace) => throw new NotSupportedException();

        public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep) => throw new NotSupportedException();
    }

    private sealed class CapturingLogger : ILogger<OutboxDispatcher>
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages => _messages;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            _messages.Add(formatter(state, exception));
            if (exception is not null)
            {
                _messages.Add(exception.ToString());
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
