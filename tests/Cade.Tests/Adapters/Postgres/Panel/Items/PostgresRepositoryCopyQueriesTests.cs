using Cade.Adapters.Postgres.Panel.Items;
using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.Panel.Items;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Panel.Items;

[Trait("Category", "Postgres")]
public sealed class PostgresRepositoryCopyQueriesTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon =
        new(year: 2026, month: 12, day: 28, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);
    private static readonly HostUser Owner = new(Id: 7, Login: "owner");
    private static readonly RepositoryId Widgets = RepositoryId.Parse("acme/widgets");
    private static readonly CommitId Head = CommitId.Parse(new string('a', 40));

    private PostgresTestDatabase _database = null!;
    private PostgresRepositoryCopyStore _store = null!;
    private PostgresRepositoryCopyQueries _queries = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _store = new PostgresRepositoryCopyStore(_database.DataSource);
        _queries = new PostgresRepositoryCopyQueries(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [Fact]
    public async Task An_item_finds_its_task_without_regard_to_case()
    {
        await RecordAsync(Issue(5), PullRequest(7));
        var ofPullRequest = await TaskAsync("pull", pullRequest: 7);
        var ofIssue = await TaskAsync("issue");
        await ExecuteAsync("insert into issues (repo, number, task_id) values ('acme/widgets', 5, @ofIssue)", new { ofIssue });
        var spelled = RepositoryId.Parse("Acme/Widgets");

        var items = await _queries.ListItemsAmongAsync([ItemOf(spelled, 7), ItemOf(spelled, 5)], Ct);

        Assert.Equal([ItemOf(Widgets, 7), ItemOf(Widgets, 5)], items.Select(item => item.Id));
        Assert.Equal([new TaskKey(ofPullRequest), new TaskKey(ofIssue)], items.Select(item => item.Task));
    }

    [Fact]
    public async Task A_pull_request_takes_its_newest_task()
    {
        await RecordAsync(PullRequest(7));
        var newer = await TaskAsync("newer", pullRequest: 7);
        await TaskAsync("older", pullRequest: 7, daysAgo: 1);

        var item = Assert.Single(await ListAsync(RepositoryItemKind.PullRequest, open: true));

        Assert.Equal(new TaskKey(newer), item.Task);
    }

    [Fact]
    public async Task Checks_of_another_commit_read_as_not_read()
    {
        await RecordAsync(PullRequest(1), PullRequest(2));
        var other = CommitId.Parse(new string('b', 40));
        await _store.RecordChecksAsync(ItemOf(Widgets, 1), Head, CommitChecksStatus.Passed, Noon, Ct);
        await _store.RecordChecksAsync(ItemOf(Widgets, 2), other, CommitChecksStatus.Passed, Noon, Ct);

        var items = await ListAsync(RepositoryItemKind.PullRequest, open: true);

        Assert.Equal([null, CommitChecksStatus.Passed], items.Select(item => item.Checks));
    }

    [Fact]
    public async Task A_closed_list_holds_the_merged_ones()
    {
        await RecordAsync(
            PullRequest(1), PullRequest(2, RepositoryItemState.Closed), PullRequest(3, RepositoryItemState.Merged),
            Issue(4) with { State = RepositoryItemState.Closed });

        var items = await ListAsync(RepositoryItemKind.PullRequest, open: false);

        Assert.Equal([3, 2], items.Select(item => item.Id.Number.Value));
    }

    [Fact]
    public async Task A_finding_is_open_until_its_decision_is_made()
    {
        await RecordAsync(Issue(1), Issue(2), Issue(3));
        var job = await SweepAsync();
        await FindingAsync(job, issue: 3, decision: null);
        await FindingAsync(job, issue: 2, decision: "accepted");

        var items = await ListAsync(RepositoryItemKind.Issue, open: true);

        Assert.Equal([true, true, false], items.Select(item => item.IsFinding));
        Assert.Equal([true, false, false], items.Select(item => item.HasOpenFinding));
    }

    private static RepositoryItemId ItemOf(RepositoryId repository, int number) => new(repository, new IssueNumber(number));

    private static RepositoryItemSnapshot Issue(int number) => new(
        Number: new IssueNumber(number), Kind: RepositoryItemKind.Issue, State: RepositoryItemState.Open, Title: "A title",
        Body: "A text", Author: Owner, Labels: [], CreatedAt: Noon.AddDays(-1), ChangedAt: Noon, ClosedAt: null,
        PullRequest: null);

    private static RepositoryItemSnapshot PullRequest(int number, RepositoryItemState state = RepositoryItemState.Open) =>
        Issue(number) with
        {
            Kind = RepositoryItemKind.PullRequest,
            State = state,
            PullRequest = new PullRequestDetail(Head: Head, HeadBranch: "fix/a", BaseBranch: "main", IsDraft: false),
        };

    private Task RecordAsync(params RepositoryItemSnapshot[] items) =>
        _store.RecordReadingAsync(
            new RepositoryReading(new WatchedRepository(Widgets, BaseBranch: "main", Owner), Noon, items), Ct);

    private Task<IReadOnlyList<CopiedItem>> ListAsync(RepositoryItemKind kind, bool open) =>
        _queries.ListItemsAsync(Widgets, kind, open, take: 10, Ct);

    private Task<long> TaskAsync(string slug, int? pullRequest = null, int daysAgo = 0) => ScalarAsync<long>(
        """
        insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, pull_request_number,
            pull_request_url, created_at)
        values ('file', @slug, @slug, 'chore', 'Acme/Widgets', 'main', @slug, 'spec', 'queued', @pullRequest,
            'pull/' || @pullRequest::text, now() - make_interval(days => @daysAgo))
        returning id
        """,
        new { slug, pullRequest, daysAgo });

    private async Task<long> SweepAsync()
    {
        var job = await ScalarAsync<long>(
            """
            insert into jobs (kind, repo, night, window_start, window_end)
            values ('night', 'acme/widgets', '2026-12-28', now(), now())
            returning id
            """);
        await ExecuteAsync(
            """
            insert into runs (id, job_id, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty, agent_cli,
                agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
            values ('night-20261228010000-sweep-1', @job, 'sweep', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image',
                'runc', 0, now(), 1, 'swept', '/records/b')
            """,
            new { job });
        return job;
    }

    private async Task FindingAsync(long job, int issue, string? decision)
    {
        var finding = await ScalarAsync<long>(
            """
            insert into findings (source, run_id, job_id, repo, text, verdict, verdict_reason, triaged_at)
            values ('sweep', 'night-20261228010000-sweep-1', @job, 'acme/widgets', 'A problem', 'file', 'It is real', now())
            returning id
            """,
            new { job });
        await ExecuteAsync(
            "insert into issues (repo, number, finding_id) values ('acme/widgets', @issue, @finding)", new { issue, finding });
        await ExecuteAsync(
            "update findings set issue_id = (select id from issues where finding_id = @finding) where id = @finding",
            new { finding });
        await ExecuteAsync(
            """
            insert into decisions (finding_id, action, category, proposal, proposed_at, decision, decided_at)
            values (@finding, 'file_finding', 'finding', 'file', now(), @decision::text,
                case when @decision::text is not null then now() end)
            """,
            new { finding, decision });
    }

    private async Task<T> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.QuerySingleAsync<T>(sql, parameters);
    }

    private async Task ExecuteAsync(string sql, object? parameters = null)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql, parameters);
    }
}
