using System.Globalization;
using System.Web;
using Cade.Adapters.GitHub;
using Cade.Adapters.GitHub.Items;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub.Items;

public sealed class GitHubItemReadTests : IAsyncLifetime
{
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";
    private const string RepositoryPath = "/repos/test/sample";
    private const string IssuesPath = "/repos/test/sample/issues";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, "test-github-token")]);

    private StubGitHubServer _server = null!;
    private GitHubItemHost _host = null!;

    public ValueTask InitializeAsync()
    {
        _server = StubGitHubServer.Start();
        _host = new GitHubItemHost(Options.Create(new GitHubOptions { ApiBaseUrl = _server.BaseAddress.ToString() }));
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task An_issue_list_tells_issues_from_pull_requests()
    {
        _server.Answer(
            "GET",
            IssuesPath,
            200,
            """
            [
              {"number":3,"title":"A pull request","body":"Text","state":"open","user":{"id":42,"login":"owner"},
               "labels":[],"pull_request":{"url":"https://example.invalid/pulls/3"}},
              {"number":4,"title":"An issue","body":"Text","state":"open","user":{"id":42,"login":"owner"},"labels":[]}
            ]
            """);

        var items = await _host.ListOpenItemsAsync(Repository, Secrets, TestContext.Current.CancellationToken);

        Assert.Equal([RepositoryItemKind.PullRequest, RepositoryItemKind.Issue], items.Select(item => item.Kind));
        Assert.Null(items[0].PullRequest);
    }

    [Fact]
    public async Task A_changed_list_asks_for_every_state_since_the_time()
    {
        _server.Answer("GET", IssuesPath, 200, "[]");
        var since = new DateTimeOffset(2026, 12, 12, 10, 30, 0, TimeSpan.Zero);

        await _host.ListChangedItemsAsync(Repository, since, Secrets, TestContext.Current.CancellationToken);

        var query = HttpUtility.ParseQueryString(Assert.Single(_server.Requests).Query);
        Assert.Equal("all", query["state"]);
        Assert.Equal(since, DateTimeOffset.Parse(query["since"]!, CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_merged_pull_request_reads_as_merged()
    {
        _server.Answer(
            "GET",
            IssuesPath,
            200,
            """
            [{"number":3,"title":"Done","body":"Text","state":"closed","user":{"id":42,"login":"owner"},"labels":[],
              "pull_request":{"url":"https://example.invalid/pulls/3","merged_at":"2026-12-12T10:30:00Z"}}]
            """);

        var items = await _host.ListChangedItemsAsync(
            Repository, DateTimeOffset.UnixEpoch, Secrets, TestContext.Current.CancellationToken);

        Assert.Equal(RepositoryItemState.Merged, Assert.Single(items).State);
    }

    [Fact]
    public async Task A_missing_author_and_a_missing_text_are_data()
    {
        _server.Answer(
            "GET", IssuesPath, 200, """[{"number":4,"title":"An issue","body":null,"state":"open","user":null,"labels":[]}]""");

        var items = await _host.ListOpenItemsAsync(Repository, Secrets, TestContext.Current.CancellationToken);

        var item = Assert.Single(items);
        Assert.Equal(new HostUser(0, "ghost"), item.Author);
        Assert.Equal("", item.Body);
    }

    [Fact]
    public async Task A_single_pull_request_comes_with_its_detail()
    {
        _server.Answer(
            "GET",
            $"{IssuesPath}/3",
            200,
            """
            {"number":3,"title":"A pull request","body":"Text","state":"open","user":{"id":42,"login":"owner"},"labels":[],
             "url":"https://example.invalid/repos/test/sample/issues/3","pull_request":{"url":"https://example.invalid/pulls/3"}}
            """);
        _server.Answer(
            "GET",
            "/repos/test/sample/pulls/3",
            200,
            $$"""
            {"number":3,"title":"A pull request","body":"Text","state":"open","user":{"id":42,"login":"owner"},"labels":[],
             "draft":true,"head":{"sha":"{{HeadSha}}","ref":"feature/one"},"base":{"ref":"main"} }
            """);

        var item = await FindAsync(3);

        Assert.NotNull(item);
        Assert.Equal(RepositoryItemKind.PullRequest, item.Kind);
        Assert.NotNull(item.PullRequest);
        Assert.Equal(HeadSha, item.PullRequest.Head.Value);
        Assert.Equal("feature/one", item.PullRequest.HeadBranch);
        Assert.Equal("main", item.PullRequest.BaseBranch);
        Assert.True(item.PullRequest.IsDraft);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(410)]
    public async Task An_item_that_is_gone_reads_as_null(int status)
    {
        _server.Answer("GET", $"{IssuesPath}/5", status, """{"message":"Gone"}""");

        var item = await FindAsync(5);

        Assert.Null(item);
        Assert.Equal($"{IssuesPath}/5", Assert.Single(_server.Requests).Path);
    }

    [Theory]
    [InlineData("other/place", 9, 1)]
    [InlineData("other/place", 5, 2)]
    public async Task An_issue_that_was_transferred_is_gone(string movedTo, int movedNumber, int requests)
    {
        _server.Answer("GET", $"{IssuesPath}/5", 200, IssueAt(movedTo, movedNumber));
        _server.Answer("GET", RepositoryPath, 200, """{"full_name":"test/sample"}""");

        var item = await FindAsync(5);

        Assert.Null(item);
        Assert.Equal(requests, _server.Requests.Count);
    }

    [Fact]
    public async Task An_issue_of_a_renamed_repository_is_found()
    {
        _server.Answer("GET", $"{IssuesPath}/5", 200, IssueAt("test/renamed", 5));
        _server.Answer("GET", RepositoryPath, 200, """{"full_name":"test/renamed"}""");

        var item = await FindAsync(5);

        Assert.NotNull(item);
        Assert.Equal(new IssueNumber(5), item.Number);
    }

    private static string IssueAt(string repository, int number) =>
        $$"""
        {"number":{{number}},"title":"An issue","body":"Text","state":"open","user":{"id":42,"login":"owner"},"labels":[],
         "url":"https://example.invalid/repos/{{repository}}/issues/{{number}}"}
        """;

    private Task<RepositoryItemSnapshot?> FindAsync(int number) =>
        _host.FindItemAsync(
            new RepositoryItemId(Repository, new IssueNumber(number)), Secrets, TestContext.Current.CancellationToken);
}
