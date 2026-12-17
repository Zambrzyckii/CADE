using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres;

[Trait("Category", "Postgres")]
public sealed class IssueTaskQueueTests : IAsyncLifetime
{
    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly string[] AgentOnly = [AgentLabels.Start];
    private static readonly string[] AgentAndBug = [AgentLabels.Start, "bug"];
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

    private static string Markdown(string kind = "chore") =>
        $"# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\n{kind}\n";

    private static NewTask IssueTask(int number, string externalId, string[]? labels = null, string kind = "chore", string project = "sample")
    {
        var id = IssueTaskIds.For(project, number);
        return new NewTask(
            TaskSource.GitHubIssue, externalId, TaskSpec.Parse(id, Markdown(kind), id.Value), Repository, BranchName.Parse("main"), 0)
        {
            IssueNumber = number,
            Labels = labels ?? [AgentLabels.Start],
        };
    }

    private async Task<long> AddIssueTask(int number, string[]? labels = null, string kind = "chore")
    {
        var result = await _queue.EnqueueAsync(IssueTask(number, $"test/sample#{number}", labels, kind), Ct);
        return result.TaskId;
    }

    private static OwnerCommand Command(
        long taskId, OwnerCommandKind kind, long commentId = 100, int attempt = 1, string text = "Use the second option.",
        DateTimeOffset? commentedAt = null) =>
        new(taskId, attempt, commentId, kind, text, commentedAt ?? new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.FromHours(1)));

    private Task SetState(long id, string status, int attempt = 1) => Execute(
        "update tasks set status = @status, attempt = @attempt, max_attempt = 3, state_since = now() - interval '1 hour' where id = @id",
        new { id, status, attempt });

    private async Task<string> ReportPurpose(long id) =>
        FailureComment.PurposeFor(DateTimeOffset.FromUnixTimeSeconds(
            await Scalar<long>("select floor(extract(epoch from state_since))::bigint from tasks where id = @id", new { id })));

    private Task SetPullRequest(long id, int number, string mergeState) => Execute(
        "update tasks set pull_request_number = @number, pull_request_url = @url, pushed_sha = @sha, merge_state = @mergeState where id = @id",
        new { id, number, url = $"https://example.invalid/pr/{number}", sha = Sha, mergeState });

    private Task InsertCommand(long task, long comment, string command, string argument, int minutesAgo) => Execute(
        """
        insert into owner_commands (comment_id, task_id, attempt, command, argument, commented_at, applied_at)
        values (@comment, @task, 1, @command, @argument, now(), now() - make_interval(mins => @minutesAgo))
        """,
        new { comment, task, command, argument, minutesAgo });

    private async Task<Claim> ClaimAsync() =>
        await _queue.ClaimAsync("w1", LeaseDuration, Ct) ?? throw new InvalidOperationException("Nothing was claimed.");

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

    private Task<double> SecondsInState(long id) => Scalar<double>(
        "select extract(epoch from (now() - state_since))::float8 from tasks where id = @id", new { id });

    [Fact]
    public async Task Issue_task_is_enqueued_with_its_issue_and_labels()
    {
        var id = await AddIssueTask(5);

        Assert.Equal("test/sample#5", await Scalar<string>("select external_id from tasks where id = @id", new { id }));
        Assert.Equal("sample-issue-5", await Scalar<string>("select slug from tasks where id = @id", new { id }));
        Assert.Equal(AgentOnly, await Scalar<string[]>("select labels from tasks where id = @id", new { id }));
        Assert.Equal(id, await Scalar<long>("select task_id from issues where repo = 'test/sample' and number = 5"));
    }

    [Fact]
    public async Task Issue_enqueue_twice_creates_one_task()
    {
        var first = await _queue.EnqueueAsync(IssueTask(5, "test/sample#5"), Ct);
        var second = await _queue.EnqueueAsync(IssueTask(5, "test/sample#5"), Ct);

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.TaskId, second.TaskId);
        Assert.Equal(1, await Scalar<int>("select count(*) from tasks"));
        Assert.Equal(1, await Scalar<int>("select count(*) from issues"));
    }

    [Fact]
    public async Task Repository_is_lowercased_in_the_external_id_and_the_issue_row()
    {
        var mixed = IssueTask(5, "Test/Sample#5") with { Repository = RepositoryId.Parse("Test/Sample") };

        var first = await _queue.EnqueueAsync(mixed, Ct);
        var second = await _queue.EnqueueAsync(mixed, Ct);

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal("test/sample#5", await Scalar<string>("select external_id from tasks where id = @id", new { id = first.TaskId }));
        Assert.Equal("Test/Sample", await Scalar<string>("select repo from tasks where id = @id", new { id = first.TaskId }));
        Assert.Equal(first.TaskId, await Scalar<long>("select task_id from issues where repo = 'test/sample' and number = 5"));
    }

    [Fact]
    public async Task Issue_row_recorded_earlier_gets_the_task()
    {
        var row = await _queue.RecordIssueAsync(Repository, 5, Ct);

        var id = await AddIssueTask(5);

        Assert.Equal(row, await Scalar<long>("select id from issues where task_id = @id", new { id }));
        Assert.Equal(1, await Scalar<int>("select count(*) from issues"));
    }

    [Fact]
    public async Task File_task_with_an_issue_id_is_rejected()
    {
        var id = IssueTaskIds.For("sample", 5);
        var task = new NewTask(
            TaskSource.File, "sample-issue-5", TaskSpec.Parse(id, Markdown(), id.Value), Repository, BranchName.Parse("main"), 0);

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => _queue.EnqueueAsync(task, Ct));

        Assert.Equal("Task id 'sample-issue-5' is reserved for issue tasks.", error.Message);
        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Issue_task_without_an_issue_number_is_a_bug()
    {
        var task = IssueTask(5, "test/sample#5") with { IssueNumber = null };

        await Assert.ThrowsAsync<ArgumentException>(() => _queue.EnqueueAsync(task, Ct));
    }

    [Fact]
    public async Task Issue_task_with_an_id_of_another_form_is_a_bug()
    {
        var id = TaskId.Parse("sample");
        var task = new NewTask(
            TaskSource.GitHubIssue, "test/sample#5", TaskSpec.Parse(id, Markdown(), id.Value), Repository, BranchName.Parse("main"), 0)
        {
            IssueNumber = 5,
        };

        await Assert.ThrowsAsync<ArgumentException>(() => _queue.EnqueueAsync(task, Ct));
    }

    [Fact]
    public async Task Slug_taken_by_another_task_is_invalid_input()
    {
        await AddIssueTask(5);
        var other = IssueTask(5, "test/other#5") with { Repository = RepositoryId.Parse("test/other") };

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => _queue.EnqueueAsync(other, Ct));

        Assert.Equal("Task sample-issue-5 already exists for another issue or file.", error.Message);
        Assert.Equal(1, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task External_id_that_is_not_the_repository_and_the_number_is_a_bug()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _queue.EnqueueAsync(IssueTask(5, "test/sample#6"), Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => _queue.EnqueueAsync(IssueTask(5, "test/other#5"), Ct));

        Assert.Equal(0, await Scalar<int>("select count(*) from tasks"));
    }

    [Fact]
    public async Task Issue_that_belongs_to_another_task_is_invalid_input_and_leaves_no_task()
    {
        var file = TaskId.Parse("other");
        var fileTask = await _queue.EnqueueAsync(
            new NewTask(TaskSource.File, "other", TaskSpec.Parse(file, Markdown(), "other"), Repository, BranchName.Parse("main"), 0), Ct);
        await Execute("insert into issues (repo, number, task_id) values ('test/sample', 5, @id)", new { id = fileTask.TaskId });

        var error = await Assert.ThrowsAsync<InvalidInputException>(() => _queue.EnqueueAsync(IssueTask(5, "test/sample#5"), Ct));

        Assert.Equal("Issue test/sample#5 already belongs to another task.", error.Message);
        Assert.Equal(1, await Scalar<int>("select count(*) from tasks"));
        Assert.Equal(fileTask.TaskId, await Scalar<long>("select task_id from issues where number = 5"));
    }

    [Fact]
    public async Task Claim_returns_the_issue_and_labels()
    {
        await AddIssueTask(5, AgentAndBug);

        var claim = await ClaimAsync();

        Assert.Equal(5, claim.Task.Issue);
        Assert.Equal(AgentAndBug, claim.Task.Labels);
        Assert.IsType<AttemptStart.Fresh>(claim.Task.Start);
    }

    [Fact]
    public async Task Claim_of_a_file_task_has_no_issue_and_no_labels()
    {
        var id = TaskId.Parse("sample");
        await _queue.EnqueueAsync(
            new NewTask(TaskSource.File, "sample", TaskSpec.Parse(id, Markdown(), "sample"), Repository, BranchName.Parse("main"), 0), Ct);

        var claim = await ClaimAsync();

        Assert.Null(claim.Task.Issue);
        Assert.Empty(claim.Task.Labels);
        Assert.IsType<AttemptStart.Fresh>(claim.Task.Start);
    }

    [Fact]
    public async Task Claim_of_a_task_with_an_open_pull_request_returns_the_continuation()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await InsertCommand(id, 55, "fix", "Shorter please", 1);

        var claim = await ClaimAsync();

        Assert.Equal(new AttemptStart.ContinuePullRequest(7, CommitId.Parse(Sha), "Shorter please"), claim.Task.Start);
    }

    [Theory]
    [InlineData("merged")]
    [InlineData("closed")]
    public async Task Claim_returns_a_finished_pull_request_with_its_state(string mergeState)
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, mergeState);

        var claim = await ClaimAsync();

        Assert.Equal(new AttemptStart.Refused($"pull request #7 was {mergeState} before CADE continued it"), claim.Task.Start);
    }

    [Fact]
    public async Task Claim_without_pushed_commit_returns_no_continuation()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await Execute("update tasks set pushed_sha = null where id = @id", new { id });

        var claim = await ClaimAsync();

        Assert.IsType<AttemptStart.Fresh>(claim.Task.Start);
    }

    [Theory]
    [InlineData("now() - interval '1 hour'", "now()", true)]
    [InlineData("now()", "now() - interval '1 hour'", false)]
    [InlineData("now()", "null", false)]
    [InlineData("null", "now()", false)]
    public async Task Claim_tells_whether_a_retry_came_after_the_pull_request_finished(string changedAt, string retriedAt, bool expected)
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "closed");
        await Execute($"update tasks set merge_changed_at = {changedAt}, retried_at = {retriedAt} where id = @id", new { id });

        var claim = await ClaimAsync();

        Assert.Equal(expected, claim.Task.Start is AttemptStart.Fresh);
    }

    [Fact]
    public async Task Request_comes_from_the_latest_fix_whatever_command_followed()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await InsertCommand(id, 51, "fix", "Shorter please", 10);
        await InsertCommand(id, 52, "answer", "Option two.", 5);

        var claim = await ClaimAsync();

        Assert.Equal("Shorter please", Assert.IsType<AttemptStart.ContinuePullRequest>(claim.Task.Start).Request);
    }

    [Fact]
    public async Task Retry_command_records_the_retry_time_and_other_commands_do_not()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");
        await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer), "\nAnswer\n", [], Ct);
        Assert.False(await Scalar<bool>("select retried_at is not null from tasks where id = @id", new { id }));

        await SetState(id, "needs_human");
        await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Retry, commentId: 101), "\nHint\n", [], Ct);

        Assert.Equal(
            new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc),
            await Scalar<DateTime>("select retried_at from tasks where id = @id", new { id }));
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(-10, false)]
    public async Task Retry_is_compared_with_the_close_by_the_time_of_the_comment(int minutesAfterClose, bool startsAfresh)
    {
        var closedAt = new DateTimeOffset(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await SetState(id, "needs_human");
        await _queue.ApplyCommandAsync(
            Command(id, OwnerCommandKind.Retry, commentedAt: closedAt.AddMinutes(minutesAfterClose)), "\nHint\n", [], Ct);
        await _queue.RecordPullRequestStateAsync(id, new PullRequestSnapshot(PullRequestState.Closed, CommitId.Parse(Sha), closedAt), [], Ct);

        var claim = await ClaimAsync();

        Assert.Equal(startsAfresh, claim.Task.Start is AttemptStart.Fresh);
    }

    [Fact]
    public async Task Fix_command_does_not_record_a_retry()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await SetState(id, "delivered");

        await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Fix, text: "Shorter please"), "\nFix\n", [], Ct);

        Assert.False(await Scalar<bool>("select retried_at is not null from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Operator_retry_records_the_retry_time()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "needs_human");

        var result = await _queue.RetryAsync(TaskId.Parse("sample-issue-5"), Ct);

        Assert.IsType<TransitionResult.Applied>(result);
        Assert.True(await Scalar<bool>("select retried_at = state_since from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Continuation_request_prefers_a_later_retry_with_text()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await InsertCommand(id, 51, "fix", "Shorter please", 10);
        await InsertCommand(id, 52, "retry", "Start again with tests.", 5);

        var claim = await ClaimAsync();

        Assert.Equal("Start again with tests.", Assert.IsType<AttemptStart.ContinuePullRequest>(claim.Task.Start).Request);
    }

    [Fact]
    public async Task Continuation_request_ignores_a_later_retry_without_text()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "open");
        await InsertCommand(id, 51, "fix", "Shorter please", 10);
        await InsertCommand(id, 52, "retry", "", 5);

        var claim = await ClaimAsync();

        Assert.Equal("Shorter please", Assert.IsType<AttemptStart.ContinuePullRequest>(claim.Task.Start).Request);
    }

    [Fact]
    public async Task Close_moves_waiting_tasks_and_leaves_leased_ones()
    {
        var waiting = await AddIssueTask(5);
        var running = await AddIssueTask(6);
        await SetState(waiting, "needs_human");
        await SetState(running, "running");

        Assert.IsType<TransitionResult.Applied>(await _queue.CloseAsync(waiting, Ct));
        Assert.IsNotType<TransitionResult.Applied>(await _queue.CloseAsync(running, Ct));

        Assert.Equal("closed", await Scalar<string>("select status from tasks where id = @id", new { id = waiting }));
        Assert.Equal("issue closed", await Scalar<string>("select status_reason from tasks where id = @id", new { id = waiting }));
        Assert.InRange(await SecondsInState(waiting), -5, 5);
        Assert.Equal("running", await Scalar<string>("select status from tasks where id = @id", new { id = running }));
        Assert.InRange(await SecondsInState(running), 3500, 3700);
    }

    [Theory]
    [InlineData("queued")]
    [InlineData("awaiting_answer")]
    [InlineData("awaiting_decision")]
    [InlineData("delivered")]
    [InlineData("needs_human")]
    public async Task Close_accepts_every_state_that_may_close(string status)
    {
        var id = await AddIssueTask(5);
        await SetState(id, status);

        Assert.IsType<TransitionResult.Applied>(await _queue.CloseAsync(id, Ct));
    }

    [Theory]
    [InlineData("running")]
    [InlineData("verifying")]
    [InlineData("reviewing")]
    [InlineData("fixing")]
    [InlineData("gated")]
    [InlineData("delivering")]
    [InlineData("closed")]
    public async Task Close_refuses_every_other_state(string status)
    {
        var id = await AddIssueTask(5);
        await SetState(id, status);

        Assert.IsNotType<TransitionResult.Applied>(await _queue.CloseAsync(id, Ct));
        Assert.Equal(status, await Scalar<string>("select status from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Answer_appends_and_requeues_with_three_more_attempts()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");
        await Execute("update tasks set status_reason = 'asked a question' where id = @id", new { id });
        var before = await Scalar<string>("select spec from tasks where id = @id", new { id });

        var outcome = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer), "\n\n## Answer\nUse the second option.\n", [], Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.AwaitingAnswer, To: TaskState.Queued), outcome);
        Assert.Equal(before + "\n\n## Answer\nUse the second option.\n", await Scalar<string>("select spec from tasks where id = @id", new { id }));
        Assert.Equal("queued", await Scalar<string>("select status from tasks where id = @id", new { id }));
        Assert.Equal(4, await Scalar<int>("select max_attempt from tasks where id = @id", new { id }));
        Assert.Null(await Scalar<string>("select status_reason from tasks where id = @id", new { id }));
        Assert.InRange(await SecondsInState(id), -5, 5);
        Assert.Equal(1, await Scalar<int>("select count(*) from owner_commands where comment_id = 100 and command = 'answer'"));
        Assert.Equal("Use the second option.", await Scalar<string>("select argument from owner_commands where comment_id = 100"));
        Assert.Equal(
            new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc),
            await Scalar<DateTime>("select commented_at at time zone 'utc' from owner_commands where comment_id = 100"));
    }

    [Fact]
    public async Task Same_comment_is_applied_once()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");

        var first = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer), "\nAnswer\n", [], Ct);
        var second = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer), "\nAnswer\n", [], Ct);

        Assert.IsType<TransitionResult.Applied>(first);
        Assert.Equal(new TransitionResult.AlreadyThere(TaskState.Queued), second);
        var spec = await Scalar<string>("select spec from tasks where id = @id", new { id });
        Assert.Equal(1, spec!.Split("\nAnswer\n").Length - 1);
        Assert.Equal(1, await Scalar<int>("select count(*) from owner_commands"));
    }

    [Fact]
    public async Task Command_for_another_state_is_not_applicable()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");
        var before = await Scalar<string>("select spec from tasks where id = @id", new { id });

        var outcome = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Retry), "\nHint\n", [], Ct);

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.AwaitingAnswer), outcome);
        Assert.Equal(0, await Scalar<int>("select count(*) from owner_commands"));
        Assert.Equal(before, await Scalar<string>("select spec from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Command_for_an_earlier_attempt_is_not_applicable()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer", attempt: 2);

        var outcome = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer, attempt: 1), "\nAnswer\n", [], Ct);

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.AwaitingAnswer), outcome);
        Assert.Equal(0, await Scalar<int>("select count(*) from owner_commands"));
    }

    [Fact]
    public async Task Retry_requeues_a_task_in_needs_human()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "needs_human", attempt: 3);

        var outcome = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Retry, attempt: 3), "\nHint\n", [], Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.NeedsHuman, To: TaskState.Queued), outcome);
        Assert.Equal(6, await Scalar<int>("select max_attempt from tasks where id = @id", new { id }));
    }

    [Fact]
    public async Task Fix_requeues_a_delivered_task_with_an_open_pull_request()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "delivered");
        await SetPullRequest(id, 7, "open");

        var outcome = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Fix, text: "Shorter please"), "\nFix\n", [], Ct);

        Assert.Equal(new TransitionResult.Applied(From: TaskState.Delivered, To: TaskState.Queued), outcome);
        Assert.Equal("queued", await Scalar<string>("select status from tasks where id = @id", new { id }));
        Assert.Equal("open", await Scalar<string>("select merge_state from tasks where id = @id", new { id }));
    }

    [Theory]
    [InlineData("merged")]
    [InlineData("closed")]
    public async Task Fix_on_a_merged_pull_request_is_not_applicable(string mergeState)
    {
        var id = await AddIssueTask(5);
        await SetState(id, "delivered");
        await SetPullRequest(id, 7, mergeState);

        var outcome = await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Fix), "\nFix\n", [], Ct);

        Assert.Equal(new TransitionResult.NotApplicable(TaskState.Delivered), outcome);
        Assert.Equal(0, await Scalar<int>("select count(*) from owner_commands"));
    }

    [Fact]
    public async Task Command_actions_are_written_with_the_transition()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");
        await Execute(
            """
            insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload)
            values (@id, 1, 1, 'post_comment', 'task/1/attempt/1/post_comment', '{}'::jsonb)
            """,
            new { id });
        var action = new NewOutboxAction(
            OutboxActionType.RemoveLabels,
            new RemoveLabelsPayload(Repository, IssueTarget.Issue(5), [AgentLabels.AwaitingOwner]),
            "command-100");

        await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer), "\nAnswer\n", [action], Ct);

        Assert.Equal(
            $"task/{id}/attempt/1/remove_labels/command-100",
            await Scalar<string>("select idempotency_key from outbox_actions where type = 'remove_labels'"));
        Assert.Equal(2, await Scalar<int>("select seq from outbox_actions where type = 'remove_labels'"));
    }

    [Fact]
    public async Task Command_action_without_a_purpose_is_a_bug()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");
        var action = new NewOutboxAction(
            OutboxActionType.RemoveLabels, new RemoveLabelsPayload(Repository, IssueTarget.Issue(5), [AgentLabels.AwaitingOwner]));

        await Assert.ThrowsAsync<ArgumentException>(
            () => _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Answer), "\nAnswer\n", [action], Ct));

        Assert.Equal("awaiting_answer", await Scalar<string>("select status from tasks where id = @id", new { id }));
        Assert.Equal(0, await Scalar<int>("select count(*) from owner_commands"));
    }

    [Fact]
    public async Task Command_actions_are_not_written_when_the_command_is_not_applicable()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "awaiting_answer");
        var action = new NewOutboxAction(
            OutboxActionType.RemoveLabels,
            new RemoveLabelsPayload(Repository, IssueTarget.Issue(5), [AgentLabels.AwaitingOwner]),
            "command-100");

        await _queue.ApplyCommandAsync(Command(id, OwnerCommandKind.Retry), "\nHint\n", [action], Ct);

        Assert.Equal(0, await Scalar<int>("select count(*) from outbox_actions"));
    }

    [Fact]
    public async Task Issue_tasks_list_includes_closed_tasks_and_failure_reports()
    {
        var first = await AddIssueTask(5);
        var second = await AddIssueTask(6);
        await SetState(first, "closed");
        await SetState(second, "needs_human", attempt: 2);
        await Execute("update tasks set status_reason = 'checks failed' where id = @id", new { id = second });
        await Execute(
            "insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload) values (@id, 2, 1, 'post_comment', @key, '{}'::jsonb)",
            new { id = second, key = OutboxKeys.For(second, 2, OutboxActionType.PostComment, await ReportPurpose(second)) });
        await Execute(
            "insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload) values (@id, 1, 1, 'post_comment', @key, '{}'::jsonb)",
            new { id = first, key = OutboxKeys.For(first, 2, OutboxActionType.PostComment, await ReportPurpose(first)) });

        var tasks = await _queue.IssueTasksAsync(Repository, Ct);

        Assert.Equal([5, 6], tasks.Select(t => t.Issue));
        Assert.Equal([TaskState.Closed, TaskState.NeedsHuman], tasks.Select(t => t.State));
        Assert.Equal([false, true], tasks.Select(t => t.FailureReported));
        Assert.Equal(["sample-issue-5", "sample-issue-6"], tasks.Select(t => t.Slug.Value));
        Assert.Equal("checks failed", tasks[1].StateReason);
        Assert.Equal(2, tasks[1].Attempt);
        Assert.Equal(second, tasks[1].TaskId);
        Assert.Equal(await Scalar<long>("select id from issues where number = 6"), tasks[1].IssueRow);
        Assert.InRange((DateTimeOffset.UtcNow - tasks[1].StateSince).TotalMinutes, 59, 61);
    }

    [Fact]
    public async Task Failure_report_of_another_attempt_does_not_count()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "needs_human", attempt: 2);
        await Execute(
            "insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload) values (@id, 1, 1, 'post_comment', @key, '{}'::jsonb)",
            new { id, key = OutboxKeys.For(id, 1, OutboxActionType.PostComment, await ReportPurpose(id)) });

        var tasks = await _queue.IssueTasksAsync(Repository, Ct);

        Assert.False(tasks.Single().FailureReported);
    }

    [Fact]
    public async Task Failure_report_of_an_earlier_waiting_period_does_not_count()
    {
        var id = await AddIssueTask(5);
        await SetState(id, "needs_human", attempt: 2);
        await Execute(
            "insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload) values (@id, 2, 1, 'post_comment', @key, '{}'::jsonb)",
            new { id, key = OutboxKeys.For(id, 2, OutboxActionType.PostComment, await ReportPurpose(id)) });
        await Execute("update tasks set state_since = state_since + interval '10 minutes' where id = @id", new { id });

        var tasks = await _queue.IssueTasksAsync(Repository, Ct);

        Assert.False(tasks.Single().FailureReported);
    }

    [Fact]
    public async Task Issue_tasks_list_carries_the_pull_request()
    {
        var id = await AddIssueTask(5);
        await SetPullRequest(id, 7, "merged");

        var task = (await _queue.IssueTasksAsync(Repository, Ct)).Single();

        Assert.Equal(7, task.PullRequestNumber);
        Assert.Equal(PullRequestState.Merged, task.MergeState);
    }

    [Fact]
    public async Task Issue_tasks_list_compares_the_repository_in_lowercase()
    {
        await AddIssueTask(5);

        var tasks = await _queue.IssueTasksAsync(RepositoryId.Parse("Test/Sample"), Ct);

        Assert.Single(tasks);
    }

    [Fact]
    public async Task Issue_tasks_list_skips_other_repositories_and_issues_without_a_task()
    {
        await AddIssueTask(5);
        await _queue.RecordIssueAsync(Repository, 9, Ct);
        await _queue.RecordIssueAsync(RepositoryId.Parse("test/other"), 1, Ct);

        var tasks = await _queue.IssueTasksAsync(Repository, Ct);

        Assert.Equal([5], tasks.Select(t => t.Issue));
    }

    [Fact]
    public async Task Record_issue_is_idempotent_and_lowercases_the_repository()
    {
        var first = await _queue.RecordIssueAsync(RepositoryId.Parse("Test/Sample"), 9, Ct);
        var second = await _queue.RecordIssueAsync(Repository, 9, Ct);

        Assert.Equal(first, second);
        Assert.Equal("test/sample", await Scalar<string>("select repo from issues where id = @first", new { first }));
        Assert.Equal(1, await Scalar<int>("select count(*) from issues"));
    }

    [Fact]
    public async Task Merge_state_is_read()
    {
        var id = await AddIssueTask(5);

        Assert.Null(await _queue.MergeStateOfAsync(id, Ct));

        await SetPullRequest(id, 7, "open");

        Assert.Equal(PullRequestState.Open, await _queue.MergeStateOfAsync(id, Ct));
    }
}
