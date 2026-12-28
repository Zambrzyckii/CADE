using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cade.Adapters.Postgres.RepositoryCopy;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Dapper;

namespace Cade.Tests.Panel.Api.Repositories;

[Trait("Category", "Postgres")]
public sealed class RepositoriesEndpointTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Noon =
        new(year: 2026, month: 12, day: 28, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);
    private static readonly HostUser Owner = new(Id: 7, Login: "owner");
    private static readonly HostUser Another = new(Id: 8, Login: "another");
    private static readonly RepositoryId Widgets = RepositoryId.Parse("acme/widgets");
    private static readonly RepositoryId Gadgets = RepositoryId.Parse("acme/gadgets");

    private PanelFixture _panel = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _panel = await PanelFixture.StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        if (_panel is not null)
        {
            await _panel.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_long_list_is_cut_at_500()
    {
        await RecordAsync(Widgets);
        await ExecuteAsync(
            """
            insert into repository_items (repo, number, kind, state, title, body, author_id, author_login, labels, created_at,
                changed_at, read_at)
            select 'acme/widgets', number, 'issue', 'open', 'A title', 'A text', 7, 'owner', '{}', now(), now(), now()
            from generate_series(1, 501) as number
            """);

        var answer = await GetAsync("/api/repositories/acme/widgets/lists/issues/open");

        var items = answer.GetProperty("items");
        Assert.Equal(500, items.GetArrayLength());
        Assert.True(answer.GetProperty("cut").GetBoolean());
        Assert.Equal(501, items[0].GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task An_unknown_word_or_repository_is_not_found()
    {
        await RecordAsync(Widgets);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync("/api/repositories/acme/widgets/lists/issues/open"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync("/api/repositories/acme/widgets/lists/issues/all"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync("/api/repositories/acme/widgets/lists/commits/open"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync("/api/repositories/acme/gadgets/lists/issues/open"));
    }

    [Fact]
    public async Task An_item_says_who_opened_it()
    {
        await RecordAsync(Widgets, Issue(1, Owner), Issue(2, Another), Issue(3, Owner), PullRequest(4));
        await FindingIssueAsync(number: 3);
        await ExecuteAsync(
            """
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status, pull_request_number,
                pull_request_url, merge_state)
            values ('file', 'pull', 'pull', 'chore', 'Acme/Widgets', 'main', 'pull', 'spec', 'delivered', 4, 'pull/4', 'open')
            """);
        var openedBy = new List<string?>();

        foreach (var number in new[] { 1, 2, 3, 4 })
        {
            var answer = await GetAsync($"/api/repositories/Acme/Widgets/items/{number}");
            openedBy.Add(answer.GetProperty("openedBy").GetString());
        }

        Assert.Equal(["you", "other", "cade", "cade"], openedBy);
    }

    [Fact]
    public async Task A_repository_counts_its_waiting_decisions()
    {
        await RecordAsync(Widgets);
        await RecordAsync(Gadgets);
        await ExecuteAsync(
            """
            insert into tasks (source, external_id, slug, kind, repo, base_branch, title, spec, status)
            select 'file', slug, slug, 'chore', 'Acme/Widgets', 'main', slug, 'spec', 'awaiting_answer'
            from unnest(array['first', 'second']) as slug
            """);

        var answer = await GetAsync("/api/repositories");

        Assert.Equal(
            [("acme/gadgets", 0), ("acme/widgets", 2)],
            answer.GetProperty("repositories").EnumerateArray().Select(CountOf));
    }

    private static (string?, int) CountOf(JsonElement line) =>
        (line.GetProperty("repository").GetString(), line.GetProperty("decisionsWaiting").GetInt32());

    private static RepositoryItemSnapshot Issue(int number, HostUser author) => new(
        Number: new IssueNumber(number), Kind: RepositoryItemKind.Issue, State: RepositoryItemState.Open, Title: "A title",
        Body: "A text", Author: author, Labels: [], CreatedAt: Noon.AddDays(-1), ChangedAt: Noon, ClosedAt: null,
        PullRequest: null);

    private static RepositoryItemSnapshot PullRequest(int number) => Issue(number, Owner) with
    {
        Kind = RepositoryItemKind.PullRequest,
        PullRequest = new PullRequestDetail(
            Head: CommitId.Parse(new string('a', 40)), HeadBranch: "fix/a", BaseBranch: "main", IsDraft: false),
    };

    private Task RecordAsync(RepositoryId repository, params RepositoryItemSnapshot[] items)
    {
        var watched = new WatchedRepository(repository, BaseBranch: "main", Owner);
        var store = new PostgresRepositoryCopyStore(_panel.Database.DataSource);

        return store.RecordReadingAsync(new RepositoryReading(watched, Noon, items), Ct);
    }

    private Task FindingIssueAsync(int number) => ExecuteAsync(
        $"""
        insert into jobs (kind, repo, night, window_start, window_end)
        values ('night', 'acme/widgets', '2026-12-28', now(), now());

        insert into runs (id, job_id, kind, base_branch, repo_commit, repo_dirty, harness_tree, harness_dirty, agent_cli,
            agent_version, model, image_id, runtime, tool_calls, started_at, duration_ms, outcome, record_path)
        select 'night-20261228010000-sweep-1', id, 'sweep', 'main', 'a', false, 'b', false, 'cli', '1', 'model', 'image',
            'runc', 0, now(), 1, 'swept', '/records/b'
        from jobs;

        insert into findings (source, run_id, job_id, repo, text, verdict, verdict_reason, triaged_at)
        select 'sweep', 'night-20261228010000-sweep-1', id, 'acme/widgets', 'A problem', 'file', 'It is real', now()
        from jobs;

        insert into issues (repo, number, finding_id) select 'acme/widgets', {number}, id from findings;

        update findings set issue_id = (select id from issues where number = {number});
        """);

    private Task<JsonElement> GetAsync(string path) => _panel.Client.GetFromJsonAsync<JsonElement>(path, Ct);

    private async Task<HttpStatusCode> StatusAsync(string path)
    {
        using var response = await _panel.Client.GetAsync(path, Ct);
        return response.StatusCode;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await _panel.Database.DataSource.OpenConnectionAsync(Ct);
        await connection.ExecuteAsync(sql);
    }
}
