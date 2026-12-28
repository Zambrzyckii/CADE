using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.RepositoryCopy;

[Trait("Category", "Postgres")]
public sealed class PostgresRepositoryCopyStoreTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly HostUser Owner = new(Id: 7, Login: "owner");
    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Gadgets = RepositoryId.Parse("Acme/Gadgets");
    private static readonly CommitId Head = CommitId.Parse(new string('a', 40));

    private PostgresTestDatabase _database = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private PostgresRepositoryCopyStore Store() => new(_database.DataSource);

    private static WatchedRepository Watched(RepositoryId repository) => new(repository, BaseBranch: "main", Owner);

    private static RepositoryReading Reading(DateTimeOffset at, params RepositoryItemSnapshot[] items) =>
        new(Watched(Widgets), at, items);

    private static RepositoryItemSnapshot Issue(int number, string title = "A title") => new(
        Number: new IssueNumber(number), Kind: RepositoryItemKind.Issue, State: RepositoryItemState.Open, Title: title,
        Body: "A text", Author: Owner, Labels: ["bug"], CreatedAt: Noon.AddDays(-1), ChangedAt: Noon, ClosedAt: null,
        PullRequest: null);

    private static RepositoryItemSnapshot PullRequest(int number) => Issue(number) with
    {
        Kind = RepositoryItemKind.PullRequest,
        PullRequest = new PullRequestDetail(Head: Head, HeadBranch: "fix/a", BaseBranch: "main", IsDraft: true),
    };

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return [.. await connection.QueryAsync<T>(sql)];
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql);
    }

    private Task RecordChecksAsync(int number, CommitId head, CommitChecksStatus? status, DateTimeOffset readAt) =>
        Store().RecordChecksAsync(new RepositoryItemId(Widgets, new IssueNumber(number)), head, status, readAt, Ct);

    private Task<IReadOnlyList<int>> NumbersAsync() => QueryAsync<int>("select number from repository_items order by number");

    private Task<IReadOnlyList<string>> LabelsAsync() =>
        QueryAsync<string>("select name from repository_labels order by name");

    [Fact]
    public async Task An_older_snapshot_changes_only_the_read_time()
    {
        await Store().RecordReadingAsync(Reading(Noon, Issue(1, "First")), Ct);
        var older = Issue(1, "Older") with { ChangedAt = Noon.AddMinutes(-1) };

        await Store().RecordItemAsync(Widgets, older, Noon.AddMinutes(5), Ct);

        Assert.Equal(["First"], await QueryAsync<string>("select title from repository_items"));
        Assert.Equal([Noon.AddMinutes(5).UtcDateTime], await QueryAsync<DateTime>("select read_at from repository_items"));
    }

    [Fact]
    public async Task A_snapshot_without_detail_keeps_the_branches()
    {
        await Store().RecordReadingAsync(Reading(Noon, PullRequest(1)), Ct);
        var closed = PullRequest(1) with
        {
            State = RepositoryItemState.Closed,
            ChangedAt = Noon.AddMinutes(1),
            ClosedAt = Noon.AddMinutes(1),
            PullRequest = null,
        };

        await Store().RecordItemAsync(Widgets, closed, Noon.AddMinutes(5), Ct);

        Assert.Equal(
            [$"closed {Head.Value} fix/a main true"],
            await QueryAsync<string>(
                "select concat_ws(' ', state, head_sha, head_branch, base_branch, draft::text) from repository_items"));
    }

    [Fact]
    public async Task A_full_reading_removes_what_it_did_not_see()
    {
        await Store().RecordFullReadingAsync(Reading(Noon, Issue(1), Issue(2)), ["bug", "docs"], Ct);
        var later = Noon.AddHours(1);

        await Store().RecordFullReadingAsync(Reading(later, Issue(2)), ["feature"], Ct);

        Assert.Equal([2], await NumbersAsync());
        Assert.Equal(["feature"], await LabelsAsync());
        Assert.Equal(new CopyState(ReadAt: later, FullReadAt: later), await Store().FindStateAsync(Widgets, Ct));
    }

    [Fact]
    public async Task A_reading_clears_the_failure_and_a_failure_keeps_the_items()
    {
        await Store().RecordReadingAsync(Reading(Noon, Issue(1)), Ct);

        await Store().RecordFailureAsync(Watched(Widgets), "GitHub is away", Noon.AddMinutes(1), Ct);

        Assert.Equal([1], await NumbersAsync());
        Assert.Equal(["GitHub is away"], await QueryAsync<string>("select failure from repository_copies"));
        Assert.Equal(
            [Noon.AddMinutes(1).UtcDateTime], await QueryAsync<DateTime?>("select failed_at from repository_copies"));

        await Store().RecordReadingAsync(Reading(Noon.AddMinutes(2), Issue(1)), Ct);

        Assert.Equal([null], await QueryAsync<string?>("select failure from repository_copies"));
        Assert.Equal([null], await QueryAsync<DateTime?>("select failed_at from repository_copies"));
    }

    [Fact]
    public async Task A_failure_of_a_repository_without_a_copy_makes_its_row()
    {
        await Store().RecordFailureAsync(Watched(Widgets), "GitHub is away", Noon, Ct);

        Assert.Equal(
            ["acme/widgets Acme/Widgets main 7 owner GitHub is away"],
            await QueryAsync<string>(
                """
                select concat_ws(' ', repo, repository, base_branch, owner_id, owner_login, failure)
                from repository_copies where read_at is null
                """));
    }

    [Fact]
    public async Task A_nul_character_is_removed_from_title_and_text()
    {
        var item = Issue(1, "Ti\0tle") with { Body = "Te\0xt" };

        await Store().RecordReadingAsync(Reading(Noon, item), Ct);

        Assert.Equal(["Title Text"], await QueryAsync<string>("select concat_ws(' ', title, body) from repository_items"));
    }

    [Fact]
    public async Task A_copy_that_is_no_longer_watched_is_removed()
    {
        await Store().RecordFullReadingAsync(Reading(Noon, Issue(1)), ["bug"], Ct);
        var other = new RepositoryReading(Watched(Gadgets), Noon, [Issue(2)]);
        await Store().RecordFullReadingAsync(other, ["docs"], Ct);

        await Store().RemoveUnwatchedAsync([Widgets], Ct);

        Assert.Equal(["acme/widgets"], await QueryAsync<string>("select repo from repository_copies"));
        Assert.Equal([1], await NumbersAsync());
        Assert.Equal(["bug"], await LabelsAsync());
    }

    [Fact]
    public async Task An_item_of_a_repository_without_a_copy_is_not_recorded()
    {
        await Store().RecordItemAsync(Widgets, Issue(1), Noon, Ct);

        Assert.Empty(await NumbersAsync());
    }

    [Fact]
    public async Task Checks_are_due_while_they_can_change()
    {
        var old = Noon.AddHours(-1);
        var recent = Noon.AddMinutes(-1);
        RepositoryItemSnapshot Changed(int number, DateTimeOffset at) => PullRequest(number) with { ChangedAt = at };
        await Store().RecordReadingAsync(
            Reading(
                Noon, Changed(1, old), Changed(2, old), Changed(3, old), Changed(4, Noon.AddMinutes(-9)), Changed(5, old),
                Changed(6, Noon.AddMinutes(-10))),
            Ct);
        await ExecuteAsync("update repository_items set checks_sha = head_sha where number = 1");
        await RecordChecksAsync(2, CommitId.Parse(new string('b', 40)), CommitChecksStatus.Passed, recent);
        await RecordChecksAsync(3, Head, CommitChecksStatus.Running, recent);
        await RecordChecksAsync(4, Head, CommitChecksStatus.Passed, recent);
        await RecordChecksAsync(5, Head, CommitChecksStatus.Passed, Noon.AddMinutes(-10));
        await RecordChecksAsync(6, Head, CommitChecksStatus.Passed, Noon.AddMinutes(-9));

        var due = await Store().ListChecksDueAsync(Widgets, Noon, Ct);

        Assert.Equal([1, 2, 3, 4, 5], due.Select(checks => checks.Item.Number.Value));
        Assert.Equal(new ChecksDue(new RepositoryItemId(Widgets, new IssueNumber(1)), Head), due[0]);
    }

    [Fact]
    public async Task Checks_of_another_account_or_a_closed_pull_request_are_never_due()
    {
        var foreign = PullRequest(1) with { Author = new HostUser(Id: 8, Login: "other") };
        var closed = PullRequest(2) with { State = RepositoryItemState.Closed, ClosedAt = Noon };
        var headless = PullRequest(3) with { PullRequest = null };
        await Store().RecordReadingAsync(Reading(Noon, foreign, closed, headless), Ct);

        Assert.Empty(await Store().ListChecksDueAsync(Widgets, Noon, Ct));
    }

    [Fact]
    public async Task A_check_reading_without_a_status_is_stored_as_not_read()
    {
        await Store().RecordReadingAsync(Reading(Noon, PullRequest(1)), Ct);
        await RecordChecksAsync(1, Head, CommitChecksStatus.Passed, Noon.AddMinutes(-1));

        await RecordChecksAsync(1, Head, status: null, Noon);

        Assert.Equal([null], await QueryAsync<string?>("select checks from repository_items"));
        Assert.Equal([Head.Value], await QueryAsync<string>("select checks_sha from repository_items"));
        Assert.Equal([Noon.UtcDateTime], await QueryAsync<DateTime?>("select checks_read_at from repository_items"));
    }
}
