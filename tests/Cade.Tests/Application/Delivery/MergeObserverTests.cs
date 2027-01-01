using System.Globalization;
using Cade.Adapters.GitHub;
using Cade.Adapters.Postgres.Delivery;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Delivery;
using Cade.Application.Delivery.Epics;
using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.Labels;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Repositories;
using Cade.Application.Queue;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Dapper;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.Delivery;

[Trait("Category", "Postgres")]
public sealed class MergeObserverTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string PushedSha = "0123456789abcdef0123456789abcdef01234567";
    private const string Token = "test-github-token";
    private const long ListedReviewer = 42;
    private const long Stranger = 7;

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly DateTimeOffset Changed = new(2026, 12, 12, 10, 30, 0, TimeSpan.Zero);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly CapturingLogger<MergeObserver> _logger = new();
    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private PostgresDeliveryLedger _deliveries = null!;
    private MergeObserver _observer = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _deliveries = new PostgresDeliveryLedger(_database.DataSource);
        _observer = new MergeObserver(
            _deliveries,
            new PostgresOutboxStore(_database.DataSource),
            _host,
            new FixedSecretStore(new SecretSet([new Secret(GitHubSecretKeys.Token, Token)])),
            new EpicLifecycle(_deliveries, new PostgresOutboxStore(_database.DataSource), _logger),
            ReviewRoundsOn(_host),
            _logger);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ReviewRounds ReviewRoundsOn(IRepositoryHost host) => new(
        _deliveries,
        host,
        new PolicyHarness(ListedReviewer),
        new FixedSecretStore(new SecretSet([new Secret(GitHubSecretKeys.Token, Token)])),
        Options.Create(new DeliveryOptions()),
        TimeProvider.System,
        _logger);

    private static PullRequestSnapshot Merged() => new(PullRequestState.Merged, CommitId.Parse(PushedSha), Changed);

    private async Task DeliveredAsync(string slug, int pullRequest)
    {
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, slug, TaskSpec.Parse(TaskId.Parse(slug), TaskFile, slug), Repository, BranchName.Parse("main"),
                0),
            Ct);
        await MarkDeliveredAsync(enqueued.Key, pullRequest);
    }

    private async Task MarkDeliveredAsync(TaskKey task, int pullRequest)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            """
            update tasks
            set status = 'delivered', pushed_sha = @sha, pull_request_number = @number,
                pull_request_url = @url, merge_state = 'open'
            where id = @id
            """,
            new { id = task, sha = PushedSha, number = pullRequest, url = $"https://example.invalid/pr/{pullRequest}" });
    }

    private async Task<string?> Scalar(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<string>(sql, parameters);
    }

    private async Task QueuedAsync(string slug, string dependsOn)
    {
        await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File,
                slug,
                TaskSpec.Parse(TaskId.Parse(slug), TaskFile + $"\n## Depends on\n- {dependsOn}\n", slug),
                Repository,
                BranchName.Parse("main"),
                0),
            Ct);
    }

    private async Task<string?> MergeStateOf(string slug)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<string>("select merge_state from tasks where slug = @slug", new { slug });
    }

    [Fact]
    public async Task Observer_records_every_finished_pull_request()
    {
        await DeliveredAsync("task-a", 1);
        await DeliveredAsync("task-b", 2);
        await DeliveredAsync("task-c", 3);
        _host.SetState(1, Merged());
        _host.SetState(2, new PullRequestSnapshot(PullRequestState.Closed, CommitId.Parse(PushedSha), Changed));

        var recorded = await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(2, recorded);
        Assert.Equal("merged", await MergeStateOf("task-a"));
        Assert.Equal("closed", await MergeStateOf("task-b"));
        Assert.Equal("open", await MergeStateOf("task-c"));
        Assert.Equal(
            "task-a,1,remove_labels,finished;task-b,2,remove_labels,finished",
            await Scalar(
                """
                select string_agg(t.slug || ',' || (a.payload->'target'->>'issueNumber') || ',' || a.type || ',' || split_part(a.idempotency_key, '/', 6), ';' order by t.slug)
                from outbox_actions a join tasks t on t.id = a.task_id where a.type = 'remove_labels'
                """));
    }

    [Fact]
    public async Task Failure_for_one_delivery_does_not_stop_the_others()
    {
        await DeliveredAsync("task-a", 1);
        await DeliveredAsync("task-b", 2);
        _host.FailStateReadFor(1, $"GitHub refused the token {Token}");
        _host.SetState(2, Merged());

        var recorded = await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(1, recorded);
        Assert.Equal("open", await MergeStateOf("task-a"));
        Assert.Equal("merged", await MergeStateOf("task-b"));
        var failure = Assert.Single(_logger.Entries, entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains("task-a", failure.Message);
        Assert.Contains(SecretSet.RedactionMarker, failure.Message);
        Assert.DoesNotContain(Token, failure.Message);
    }

    [Fact]
    public async Task Unreachable_pull_request_logs_the_cade_message_and_is_observed_again()
    {
        await DeliveredAsync("task-a", 1);
        await using var server = StubGitHubServer.Start();
        var host = new GitHubRepositoryHost(Options.Create(new GitHubOptions { ApiBaseUrl = server.BaseAddress.ToString() }));
        var observer = new MergeObserver(
            _deliveries,
            new PostgresOutboxStore(_database.DataSource),
            host,
            new FixedSecretStore(new SecretSet([new Secret(GitHubSecretKeys.Token, Token)])),
            new EpicLifecycle(_deliveries, new PostgresOutboxStore(_database.DataSource), _logger),
            ReviewRoundsOn(host),
            _logger);

        var unreachable = await observer.ObserveOnceAsync(Ct);

        Assert.Equal(0, unreachable);
        Assert.Equal("open", await MergeStateOf("task-a"));
        var failure = Assert.Single(_logger.Entries, entry => entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains("GitHub answered 404 for test/sample#1, which does not exist or is gone.", failure.Message);
        Assert.DoesNotContain("Not Found", failure.Message);

        server.Answer(
            "GET",
            "/repos/test/sample/pulls/1",
            200,
            $$"""
            {"number":1,"state":"closed","merged":true,"closed_at":"2026-12-12T10:30:00Z","merged_at":"2026-12-12T10:30:00Z",
             "head":{"sha":"{{PushedSha}}"} }
            """);
        var recorded = await observer.ObserveOnceAsync(Ct);

        Assert.Equal(1, recorded);
        Assert.Equal("merged", await MergeStateOf("task-a"));
    }

    [Fact]
    public async Task Pass_without_open_deliveries_still_parks_tasks_blocked_by_a_closed_dependency()
    {
        await DeliveredAsync("task-a", 1);
        _host.SetState(1, new PullRequestSnapshot(PullRequestState.Closed, CommitId.Parse(PushedSha), Changed));
        await _observer.ObserveOnceAsync(Ct);
        await QueuedAsync("task-b", "task-a");

        var recorded = await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(0, recorded);
        Assert.Equal("needs_human", await Scalar("select status from tasks where slug = 'task-b'"));
        Assert.Equal(
            "dependency task-a was closed without merge", await Scalar("select status_reason from tasks where slug = 'task-b'"));
        var entry = Assert.Single(
            _logger.Entries, entry => entry.Message.Contains("task-b", StringComparison.Ordinal));
        Assert.Contains("task-a", entry.Message);
    }

    [Fact]
    public async Task Retried_dependent_of_a_closed_task_is_parked_on_the_next_pass()
    {
        await DeliveredAsync("task-a", 1);
        await QueuedAsync("task-b", "task-a");
        _host.SetState(1, new PullRequestSnapshot(PullRequestState.Closed, CommitId.Parse(PushedSha), Changed));
        await _observer.ObserveOnceAsync(Ct);
        await _queue.RetryAsync(TaskId.Parse("task-b"), Ct);
        Assert.Equal("queued", await Scalar("select status from tasks where slug = 'task-b'"));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal("needs_human", await Scalar("select status from tasks where slug = 'task-b'"));
    }

    [Fact]
    public async Task Dependents_are_parked_once()
    {
        await DeliveredAsync("task-a", 1);
        await QueuedAsync("task-b", "task-a");
        _host.SetState(1, new PullRequestSnapshot(PullRequestState.Closed, CommitId.Parse(PushedSha), Changed));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal("needs_human", await Scalar("select status from tasks where slug = 'task-b'"));
        var entry = Assert.Single(
            _logger.Entries, entry => entry.Message.Contains("task-b", StringComparison.Ordinal));
        Assert.Contains("task-a", entry.Message);
        Assert.Empty(await _deliveries.ParkBlockedTasksAsync(Ct));
    }

    private static PullRequestSnapshot OpenWith(params string[] labels) =>
        new(PullRequestState.Open, CommitId.Parse(PushedSha), null) { Labels = labels };

    private async Task<IReadOnlyList<(string Type, string Key)>> ActionsAsync()
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return [.. (await connection.QueryAsync<(string, string)>(
            "select type, idempotency_key from outbox_actions order by seq")).Select(row => (row.Item1, row.Item2))];
    }

    private async Task SetStateAsync(string slug, string status, int attempt, string stateSince)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            "update tasks set status = @status, attempt = @attempt, state_since = @stateSince::timestamptz where slug = @slug",
            new { slug, status, attempt, stateSince });
    }

    private static long Epoch(string stateSince) =>
        DateTimeOffset.Parse(stateSince, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeSeconds();

    [Fact]
    public async Task Delivered_pull_request_gets_the_awaiting_label_back()
    {
        await DeliveredAsync("task-a", 1);
        await SetStateAsync("task-a", "delivered", 1, "2026-12-14 10:00:00+00");
        _host.SetState(1, OpenWith(AgentLabels.Routine));

        await _observer.ObserveOnceAsync(Ct);
        await _observer.ObserveOnceAsync(Ct);

        var id = await Scalar("select id::text from tasks where slug = 'task-a'");
        var action = Assert.Single(await ActionsAsync());
        Assert.Equal("add_labels", action.Type);
        Assert.Equal($"task/{id}/attempt/1/add_labels/restore-pr-{Epoch("2026-12-14 10:00:00+00")}", action.Key);
        var payload = Assert.IsType<AddLabelsPayload>(
            OutboxPayloadCodec.Deserialize(
                action.Key, OutboxActionType.AddLabels, (await Scalar("select payload::text from outbox_actions"))!));
        Assert.Equal(IssueTarget.Issue(1), payload.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], payload.Labels);
        Assert.Equal(Repository, payload.Repository);
    }

    [Fact]
    public async Task Delivered_pull_request_with_the_label_gets_no_action()
    {
        await DeliveredAsync("task-a", 1);
        _host.SetState(1, OpenWith(AgentLabels.AwaitingOwner));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Empty(await ActionsAsync());
    }

    [Fact]
    public async Task Pull_request_of_a_task_that_does_not_wait_loses_the_label()
    {
        await DeliveredAsync("task-a", 1);
        await SetStateAsync("task-a", "queued", 1, "2026-12-14 10:00:00+00");
        _host.SetState(1, OpenWith(AgentLabels.Routine, AgentLabels.AwaitingOwner));

        await _observer.ObserveOnceAsync(Ct);
        await _observer.ObserveOnceAsync(Ct);

        var id = await Scalar("select id::text from tasks where slug = 'task-a'");
        var action = Assert.Single(await ActionsAsync());
        Assert.Equal("remove_labels", action.Type);
        Assert.Equal($"task/{id}/attempt/1/remove_labels/clear-pr-{Epoch("2026-12-14 10:00:00+00")}", action.Key);
        var payload = Assert.IsType<RemoveLabelsPayload>(
            OutboxPayloadCodec.Deserialize(
                action.Key, OutboxActionType.RemoveLabels, (await Scalar("select payload::text from outbox_actions"))!));
        Assert.Equal(IssueTarget.Issue(1), payload.Target);
        Assert.Equal([WritableLabel.AwaitingOwner], payload.Labels);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("verifying")]
    [InlineData("reviewing")]
    [InlineData("fixing")]
    [InlineData("gated")]
    [InlineData("delivering")]
    public async Task Pull_request_of_a_task_in_a_leased_state_or_delivering_is_left_alone(string status)
    {
        await DeliveredAsync("task-a", 1);
        await SetStateAsync("task-a", status, 2, "2026-12-14 10:00:00+00");
        _host.SetState(1, OpenWith(AgentLabels.AwaitingOwner));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Empty(await ActionsAsync());
    }

    [Fact]
    public async Task Restore_follows_a_new_waiting_period()
    {
        await DeliveredAsync("task-a", 1);
        await SetStateAsync("task-a", "delivered", 1, "2026-12-14 10:00:00+00");
        _host.SetState(1, OpenWith());
        await _observer.ObserveOnceAsync(Ct);

        await SetStateAsync("task-a", "delivered", 2, "2026-12-14 11:00:00+00");
        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(2, (await ActionsAsync()).Count);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Unlisted_or_late_review_text_starts_no_round(bool listed, bool inside)
    {
        await DeliveredAsync("task-a", 1);
        var now = DateTimeOffset.UtcNow;
        await SetStateAsync("task-a", "delivered", 1, now.AddMinutes(-20).ToString("O", CultureInfo.InvariantCulture));
        _host.SetState(1, OpenWith(AgentLabels.AwaitingOwner));
        var author = new HostUser(listed ? ListedReviewer : Stranger, "reviewer");
        var writtenAt = now.AddMinutes(inside ? -10 : -2);
        _host.AddComment(1, new IssueCommentSnapshot(1, author, "Rename it.", writtenAt));
        _host.AddReview(1, new ReviewSnapshot(2, author, "Rename it.", ReviewState.ChangesRequested, writtenAt));
        _host.AddReviewComment(1, new ReviewCommentSnapshot(3, author, "Rename it.", "src/Sample.cs", writtenAt));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(
            "false,0,0",
            await Scalar(
                """
                select started::text || ',' || jsonb_array_length(texts) || ',' || cardinality(reviewer_ids)
                from review_rounds
                """));
        Assert.Equal("delivered", await Scalar("select status from tasks where slug = 'task-a'"));
        Assert.Empty(await ActionsAsync());
    }

    // The state begins at a fraction of a second and the texts carry the second alone, as GitHub dates them.
    [Theory]
    [InlineData(0, "true,3")]
    [InlineData(-1, "false,0")]
    public async Task Review_texts_count_from_the_second_of_the_delivery(int secondsAfter, string round)
    {
        await DeliveredAsync("task-a", 1);
        var second = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(-20).ToUnixTimeSeconds());
        await SetStateAsync("task-a", "delivered", 1, second.AddSeconds(0.4).ToString("O", CultureInfo.InvariantCulture));
        _host.SetState(1, OpenWith(AgentLabels.AwaitingOwner));
        var author = new HostUser(ListedReviewer, "reviewer");
        var writtenAt = second.AddSeconds(secondsAfter);
        _host.AddComment(1, new IssueCommentSnapshot(1, author, "Rename it.", writtenAt));
        _host.AddReview(1, new ReviewSnapshot(2, author, "Rename it.", ReviewState.ChangesRequested, writtenAt));
        _host.AddReviewComment(1, new ReviewCommentSnapshot(3, author, "Rename it.", "src/Sample.cs", writtenAt));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(round, await Scalar("select started::text || ',' || jsonb_array_length(texts) from review_rounds"));
        Assert.Equal(second, _host.LastCommentsSince);
    }

    private async Task<TaskKey> DeliveredIssueTaskAsync()
    {
        var slug = IssueTaskIds.For("sample", 5);
        var spec = TaskSpec.Parse(slug, TaskFile, slug.Value);
        var enqueued = await _queue.EnqueueAsync(NewTask.ForIssue(Repository, 5, spec, BranchName.Parse("main"), []), Ct);
        await MarkDeliveredAsync(enqueued.Key, 1);
        var delivered = DateTimeOffset.UtcNow.AddMinutes(-20).ToString("O", CultureInfo.InvariantCulture);
        await SetStateAsync(slug.Value, "delivered", 2, delivered);
        _host.SetState(1, OpenWith(AgentLabels.AwaitingOwner));

        return enqueued.Key;
    }

    private void OwnerWritesOnThePullRequest(string body) =>
        _host.AddComment(1, new IssueCommentSnapshot(1, _host.TokenUser, body, DateTimeOffset.UtcNow.AddMinutes(-10)));

    private Task<string?> RoundsAsync() => Scalar("select count(*)::text from review_rounds");

    private async Task AssertWindowLeftForAFixAsync()
    {
        Assert.Equal("0", await RoundsAsync());
        Assert.Single(_logger.Entries, entry => entry.Message.Contains("a /fix of the owner waits", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_typed_fix_holds_the_window()
    {
        await DeliveredIssueTaskAsync();
        OwnerWritesOnThePullRequest("/fix rename the field");

        await _observer.ObserveOnceAsync(Ct);

        await AssertWindowLeftForAFixAsync();
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(-1, "1")]
    public async Task A_fix_holds_the_window_from_the_second_of_the_delivery(int secondsAfter, string rounds)
    {
        await DeliveredIssueTaskAsync();
        var second = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(-20).ToUnixTimeSeconds());
        await Scalar("update tasks set state_since = @since", new { since = second.AddSeconds(0.4) });
        var writtenAt = second.AddSeconds(secondsAfter);
        _host.AddComment(1, new IssueCommentSnapshot(1, _host.TokenUser, "/fix rename the field", writtenAt));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(rounds, await RoundsAsync());
    }

    [Fact]
    public async Task A_fix_of_the_panel_holds_the_window()
    {
        var task = await DeliveredIssueTaskAsync();
        var key = OutboxKeys.For(task, 2, OutboxActionType.PostCommand, OutboxPurpose.For("form", "first"));
        OwnerWritesOnThePullRequest($"/fix rename the field\n\n{CommandMarker.ForKey(key)}");

        await _observer.ObserveOnceAsync(Ct);

        await AssertWindowLeftForAFixAsync();
    }

    [Theory]
    [InlineData("pending", true)]
    [InlineData("done", false)]
    public async Task A_fix_written_after_the_comments_were_listed_holds_the_window(string status, bool reviewed)
    {
        var task = await DeliveredIssueTaskAsync();
        if (reviewed)
        {
            var reviewer = new HostUser(ListedReviewer, "reviewer");
            _host.AddComment(1, new IssueCommentSnapshot(1, reviewer, "Rename it.", DateTimeOffset.UtcNow.AddMinutes(-10)));
        }

        var outbox = new PostgresOutboxStore(_database.DataSource);
        _host.BeforeListComments = async () =>
        {
            await outbox.EnqueueForTaskAsync(task, 2, TaskState.Delivered, [FixOfThePage()], Ct);
            await Scalar("update outbox_actions set status = @status", new { status });
        };

        await _observer.ObserveOnceAsync(Ct);

        await AssertWindowLeftForAFixAsync();
        Assert.Equal("delivered", await Scalar("select status from tasks"));
    }

    [Fact]
    public async Task A_round_waits_for_a_fix_that_is_being_written()
    {
        var task = await DeliveredIssueTaskAsync();
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await using var writing = await connection.BeginTransactionAsync(Ct);
        await connection.ExecuteAsync("select id from tasks for update", transaction: writing);
        await connection.ExecuteAsync(
            """
            insert into outbox_actions (task_id, attempt, seq, type, idempotency_key, payload)
            values (@task, 2, 1, @type, 'first', @payload::jsonb)
            """,
            new
            {
                task = task.Value,
                type = OutboxActionTypeNames.Name(OutboxActionType.PostCommand),
                payload = OutboxPayloadCodec.Serialize(FixOfThePage().Payload),
            },
            writing);
        var round = new ReviewRound(task, new PullRequestNumber(1), DateTimeOffset.UtcNow, [], "");

        var recording = _deliveries.RecordReviewRoundAsync(round, "", [], Ct);
        const string Waiting =
            "select count(*)::text from pg_stat_activity where datname = current_database() and wait_event_type = 'Lock'";
        while (!recording.IsCompleted && await Scalar(Waiting) == "0")
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
        }

        await writing.CommitAsync(Ct);

        Assert.Equal(ReviewRoundResult.FixWaits, await recording);
        Assert.Equal("0", await RoundsAsync());
    }

    private static PurposedOutboxAction FixOfThePage() => new(
        OutboxActionType.PostCommand,
        new PostCommandPayload(Repository, new IssueNumber(1), OwnerCommandKind.Fix, "/fix rename the field"),
        OutboxPurpose.For("form", "first"));

    [Fact]
    public async Task A_command_that_is_not_posted_yet_holds_the_window()
    {
        var task = await DeliveredIssueTaskAsync();
        var outbox = new PostgresOutboxStore(_database.DataSource);
        var written = await outbox.EnqueueForTaskAsync(task, 2, TaskState.Delivered, [FixOfThePage()], Ct);
        Assert.Equal(new OutboxWriteResult.Written(1), written);

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal("0", await RoundsAsync());

        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync("update outbox_actions set status = 'failed'");
        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal("1", await RoundsAsync());
    }
}
