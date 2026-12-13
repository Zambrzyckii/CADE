using Cade.Adapters.GitHub;
using Cade.Adapters.Postgres;
using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Application;

[Trait("Category", "Postgres")]
public sealed class MergeObserverTests : IAsyncLifetime
{
    private const string TaskFile = "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";
    private const string PushedSha = "0123456789abcdef0123456789abcdef01234567";
    private const string Token = "test-github-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");
    private static readonly DateTimeOffset Changed = new(2026, 12, 12, 10, 30, 0, TimeSpan.Zero);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly CapturingLogger<MergeObserver> _logger = new();
    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;
    private MergeObserver _observer = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
        _observer = new MergeObserver(_queue, _host, new SecretStore(new SecretSet([new Secret(GitHubSecretKeys.Token, Token)])), _logger);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PullRequestState Merged() => new(PullRequestStatus.Merged, CommitId.Parse(PushedSha), Changed);

    private async Task DeliveredAsync(string slug, int pullRequest)
    {
        var enqueued = await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, slug, TaskSpec.Parse(TaskId.Parse(slug), TaskFile, slug), Repository, BranchName.Parse("main"), 0),
            Ct);
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(
            """
            update tasks
            set status = 'delivered', pushed_sha = @sha, pull_request_number = @number,
                pull_request_url = @url, merge_state = 'open'
            where id = @id
            """,
            new { id = enqueued.TaskId, sha = PushedSha, number = pullRequest, url = $"https://example.invalid/pr/{pullRequest}" });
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
        _host.SetState(2, new PullRequestState(PullRequestStatus.Closed, CommitId.Parse(PushedSha), Changed));

        var recorded = await _observer.ObserveOnceAsync(Ct);

        Assert.Equal(2, recorded);
        Assert.Equal("merged", await MergeStateOf("task-a"));
        Assert.Equal("closed", await MergeStateOf("task-b"));
        Assert.Equal("open", await MergeStateOf("task-c"));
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
    public async Task Pass_without_open_deliveries_still_parks_tasks_blocked_by_a_closed_dependency()
    {
        await DeliveredAsync("task-a", 1);
        _host.SetState(1, new PullRequestState(PullRequestStatus.Closed, CommitId.Parse(PushedSha), Changed));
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
        _host.SetState(1, new PullRequestState(PullRequestStatus.Closed, CommitId.Parse(PushedSha), Changed));
        await _observer.ObserveOnceAsync(Ct);
        await _queue.RetryAsync(TaskId.Parse("task-b"), Ct);
        Assert.Equal("queued", await Scalar("select status from tasks where slug = 'task-b'"));

        await _observer.ObserveOnceAsync(Ct);

        Assert.Equal("needs_human", await Scalar("select status from tasks where slug = 'task-b'"));
    }

    private sealed class SecretStore(SecretSet secrets) : ISecretStore
    {
        public SecretSet Load() => secrets;
    }
}
