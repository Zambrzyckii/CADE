using Cade.Adapters.GitHub;
using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.Intake;
using Cade.Application.Ports.Repositories;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.RepositoryCopy;

[Trait("Category", "Postgres")]
public sealed class RepositoryCopierTests : IAsyncLifetime
{
    private const string Token = "made-up-token-value";

    private static readonly DateTimeOffset Noon = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Gadgets = RepositoryId.Parse("Acme/Gadgets");
    private static readonly CommitId Head = CommitId.Parse(new string('a', 40));

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly MovableClock _clock = new(Noon);
    private readonly FakeItemHost _items;
    private PostgresTestDatabase _database = null!;

    public RepositoryCopierTests() => _items = new FakeItemHost(_host);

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

    private RepositoryCopier Copier(params RepositoryId[] watched)
    {
        var repositories = watched.Select(repository => new IntakeRepository { Repository = repository.Value }).ToList();
        var secrets = new SecretSet([new Secret(GitHubSecretKeys.Token, Token)]);

        return new RepositoryCopier(
            options: Options.Create(new IntakeOptions { Repositories = repositories }),
            items: _items,
            host: _host,
            store: Store(),
            secrets: new FixedSecretStore(secrets),
            time: _clock,
            logger: NullLogger<RepositoryCopier>.Instance);
    }

    private RepositoryItemSnapshot Issue(int number) => new(
        Number: new IssueNumber(number), Kind: RepositoryItemKind.Issue, State: RepositoryItemState.Open, Title: "A title",
        Body: "A text", Author: _host.TokenUser, Labels: ["bug"], CreatedAt: Noon.AddDays(-40), ChangedAt: Noon.AddDays(-1),
        ClosedAt: null, PullRequest: null);

    private RepositoryItemSnapshot PullRequest(int number) => Issue(number) with
    {
        Kind = RepositoryItemKind.PullRequest,
        PullRequest = new PullRequestDetail(Head: Head, HeadBranch: "fix/a", BaseBranch: "main", IsDraft: false),
    };

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return [.. await connection.QueryAsync<T>(sql)];
    }

    private Task<IReadOnlyList<int>> NumbersAsync() => QueryAsync<int>("select number from repository_items order by number");

    [Fact]
    public async Task The_first_pass_is_a_full_reading()
    {
        _items.Add(Widgets, Issue(1));
        _items.Add(Widgets, Issue(2));
        _items.SetLabels(Widgets, "bug");

        var report = await Copier(Widgets).CopyOnceAsync(Ct);

        Assert.Equal(new CopyReport(Repositories: 1, Items: 2, ChecksRead: 0, Failed: 0), report);
        Assert.Equal([1, 2], await NumbersAsync());
        Assert.Equal(["bug"], await QueryAsync<string>("select name from repository_labels"));
        Assert.Equal(1, _items.Calls(nameof(IItemHost.ListOpenItemsAsync)));
        Assert.Equal(1, _items.Calls(nameof(IItemHost.ListLabelsAsync)));
    }

    [Fact]
    public async Task A_later_pass_asks_only_for_what_changed()
    {
        var copier = Copier(Widgets);
        await copier.CopyOnceAsync(Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));

        await copier.CopyOnceAsync(Ct);

        Assert.Equal(Noon.AddMinutes(-2), _items.LastChangedSince);
        Assert.Equal(2, _items.Calls(nameof(IItemHost.ListChangedItemsAsync)));
        Assert.Equal(1, _items.Calls(nameof(IItemHost.ListOpenItemsAsync)));
        Assert.Equal(1, _items.Calls(nameof(IItemHost.ListLabelsAsync)));
    }

    [Fact]
    public async Task A_full_reading_comes_again_after_an_hour()
    {
        var copier = Copier(Widgets);
        await copier.CopyOnceAsync(Ct);
        _clock.Advance(TimeSpan.FromMinutes(61));

        await copier.CopyOnceAsync(Ct);

        Assert.Equal(2, _items.Calls(nameof(IItemHost.ListOpenItemsAsync)));
        Assert.Equal(2, _items.Calls(nameof(IItemHost.ListLabelsAsync)));
    }

    [Fact]
    public async Task An_item_closed_long_ago_is_not_kept()
    {
        _items.Add(Widgets, Issue(1));
        _items.Add(Widgets, Issue(2) with { State = RepositoryItemState.Closed, ClosedAt = Noon.AddDays(-31) });

        await Copier(Widgets).CopyOnceAsync(Ct);

        Assert.Equal([1], await NumbersAsync());
    }

    [Fact]
    public async Task The_pull_request_list_wins_over_the_issue_list()
    {
        _items.Add(Widgets, PullRequest(1));

        await Copier(Widgets).CopyOnceAsync(Ct);

        Assert.Equal(
            [$"{Head.Value} fix/a main"],
            await QueryAsync<string>("select concat_ws(' ', head_sha, head_branch, base_branch) from repository_items"));
    }

    [Fact]
    public async Task A_failing_repository_is_recorded_and_the_next_one_is_read()
    {
        _items.Add(Widgets, Issue(1));
        _items.Add(Gadgets, Issue(2));
        _items.Fail(nameof(IItemHost.ListOpenItemsAsync), Widgets, $"The host refused {Token}.");

        var report = await Copier(Widgets, Gadgets).CopyOnceAsync(Ct);

        Assert.Equal(new CopyReport(Repositories: 1, Items: 1, ChecksRead: 0, Failed: 1), report);
        Assert.Equal(
            [$"acme/widgets The host refused {SecretSet.RedactionMarker}."],
            await QueryAsync<string>("select concat_ws(' ', repo, failure) from repository_copies where failure is not null"));
        Assert.Equal([2], await NumbersAsync());
    }

    [Fact]
    public async Task Checks_that_cannot_be_read_are_stored_as_not_read()
    {
        _items.Add(Widgets, PullRequest(1));
        _items.FailChecks(Head, "The checks were refused.");

        var report = await Copier(Widgets).CopyOnceAsync(Ct);

        Assert.Equal(new CopyReport(Repositories: 1, Items: 1, ChecksRead: 0, Failed: 0), report);
        Assert.Equal([null], await QueryAsync<string?>("select checks from repository_items"));
        Assert.Equal([Noon.UtcDateTime], await QueryAsync<DateTime?>("select checks_read_at from repository_items"));
        Assert.Equal([null], await QueryAsync<string?>("select failure from repository_copies"));
    }

    [Fact]
    public async Task A_repository_that_left_the_settings_loses_its_copy()
    {
        var left = new WatchedRepository(Gadgets, BaseBranch: "main", _host.TokenUser);
        await Store().RecordReadingAsync(new RepositoryReading(left, Noon, [Issue(2)]), Ct);

        await Copier(Widgets).CopyOnceAsync(Ct);

        Assert.Equal(["acme/widgets"], await QueryAsync<string>("select repo from repository_copies"));
        Assert.Empty(await NumbersAsync());
    }
}
