using System.Collections.Specialized;
using System.Web;
using Cade.Adapters.GitHub;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Labels;
using Cade.Domain.Errors;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub;

public sealed class GitHubIssueApiTests : IAsyncLifetime
{
    private const string Token = "test-github-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, Token)]);

    private static readonly HostUser Owner = new(42, "owner");

    private StubGitHubServer _server = null!;
    private GitHubRepositoryHost _host = null!;

    public ValueTask InitializeAsync()
    {
        _server = StubGitHubServer.Start();
        _host = new GitHubRepositoryHost(Options.Create(new GitHubOptions { ApiBaseUrl = _server.BaseAddress.ToString() }));
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => _server.DisposeAsync();

    [Fact]
    public async Task Token_user_is_read_from_the_user_endpoint()
    {
        _server.Answer("GET", "/user", 200, """{"id":42,"login":"owner"}""");

        var user = await _host.IdentityAsync(Secrets, TestContext.Current.CancellationToken);

        Assert.Equal(Owner, user);
        var request = Assert.Single(_server.Requests);
        Assert.Contains(Token, request.Authorization);
    }

    [Fact]
    public async Task Open_issue_list_filters_by_label_state_and_creator()
    {
        _server.Answer("GET", "/repos/test/sample/issues", 200, "[]");

        var issues = await _host.ListOpenIssuesAsync(Repository, "agent", Owner, Secrets, TestContext.Current.CancellationToken);

        Assert.Empty(issues);
        var query = QueryOf(Assert.Single(_server.Requests));
        Assert.Equal("agent", query["labels"]);
        Assert.Equal("open", query["state"]);
        Assert.Equal("owner", query["creator"]);
        Assert.Equal("100", query["per_page"]);
        Assert.Equal("created", query["sort"]);
        Assert.Equal("asc", query["direction"]);
    }

    [Fact]
    public async Task Pull_requests_in_the_list_are_marked()
    {
        _server.Answer(
            "GET",
            "/repos/test/sample/issues",
            200,
            """
            [
              {"number":3,"title":"A pull request","body":null,"state":"open","user":{"id":42,"login":"owner"},
               "labels":[{"name":"agent"}],"pull_request":{"url":"https://example.invalid/pulls/3"}},
              {"number":4,"title":"An issue","body":"Text","state":"open","user":{"id":42,"login":"owner"},
               "labels":[{"name":"agent"},{"name":"agent:routine"}]}
            ]
            """);

        var issues = await _host.ListOpenIssuesAsync(Repository, "agent", Owner, Secrets, TestContext.Current.CancellationToken);

        Assert.Equal(2, issues.Count);
        Assert.True(issues[0].IsPullRequest);
        Assert.Equal("", issues[0].Body);
        Assert.False(issues[1].IsPullRequest);
        Assert.Equal("Text", issues[1].Body);
        Assert.Equal(["agent", "agent:routine"], issues[1].Labels);
        Assert.Equal(Owner, issues[1].Author);
        Assert.Equal(IssueState.Open, issues[1].State);
    }

    [Fact]
    public async Task Missing_issue_reads_as_null()
    {
        var issue = await _host.FindIssueAsync(Repository, new IssueNumber(5), Secrets, TestContext.Current.CancellationToken);

        Assert.Null(issue);
        Assert.Equal("/repos/test/sample/issues/5", Assert.Single(_server.Requests).Path);
    }

    [Fact]
    public async Task Deleted_issue_reads_as_null()
    {
        _server.Answer("GET", "/repos/test/sample/issues/5", 410, """{"message":"This issue was deleted"}""");

        var issue = await _host.FindIssueAsync(Repository, new IssueNumber(5), Secrets, TestContext.Current.CancellationToken);

        Assert.Null(issue);
        Assert.Equal("/repos/test/sample/issues/5", Assert.Single(_server.Requests).Path);
    }

    [Fact]
    public async Task Closed_issue_reads_as_closed()
    {
        _server.Answer(
            "GET",
            "/repos/test/sample/issues/5",
            200,
            """{"number":5,"title":"Done","body":"Text","state":"closed","user":{"id":42,"login":"owner"},"labels":[]}""");

        var issue = await _host.FindIssueAsync(Repository, new IssueNumber(5), Secrets, TestContext.Current.CancellationToken);

        Assert.NotNull(issue);
        Assert.Equal(5, issue.Number);
        Assert.Equal("Done", issue.Title);
        Assert.Equal(IssueState.Closed, issue.State);
        Assert.Empty(issue.Labels);
    }

    [Fact]
    public async Task Comments_are_read_since_the_time()
    {
        _server.Answer(
            "GET",
            "/repos/test/sample/issues/5/comments",
            200,
            """
            [
              {"id":12,"body":"Second","created_at":"2026-12-12T11:00:00Z","user":{"id":7,"login":"someone"}},
              {"id":11,"body":"First","created_at":"2026-12-12T10:30:00Z","user":{"id":42,"login":"owner"}}
            ]
            """);
        var since = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

        var comments = await _host.ListCommentsAsync(
            Repository, new IssueNumber(5), since, Secrets, TestContext.Current.CancellationToken);

        Assert.Equal("2026-12-12T10:00:00Z", QueryOf(Assert.Single(_server.Requests))["since"]);
        Assert.Equal([11L, 12L], comments.Select(comment => comment.Id));
        Assert.Equal(Owner, comments[0].Author);
        Assert.Equal(new HostUser(7, "someone"), comments[1].Author);
        Assert.Equal("First", comments[0].Body);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 10, 30, 0, TimeSpan.Zero), comments[0].CreatedAt);
    }

    [Fact]
    public async Task Comment_with_the_marker_is_found()
    {
        _server.Answer("GET", "/user", 200, """{"id":42,"login":"owner"}""");
        _server.Answer(
            "GET",
            "/repos/test/sample/issues/5/comments",
            200,
            """
            [
              {"id":11,"body":"Plain","created_at":"2026-12-12T10:30:00Z","user":{"id":42,"login":"owner"}},
              {"id":12,"body":"Text <!-- cade key=a -->","created_at":"2026-12-12T11:00:00Z","user":{"id":42,"login":"owner"}}
            ]
            """);
        var ct = TestContext.Current.CancellationToken;

        var found = await _host.FindCommentAsync(Repository, new IssueNumber(5), "<!-- cade key=a -->", Secrets, ct);
        var missing = await _host.FindCommentAsync(Repository, new IssueNumber(5), "<!-- cade key=b -->", Secrets, ct);

        Assert.Equal(12L, found);
        Assert.Null(missing);
    }

    [Fact]
    public async Task Comment_with_the_marker_by_another_user_is_ignored()
    {
        _server.Answer("GET", "/user", 200, """{"id":42,"login":"owner"}""");
        _server.Answer(
            "GET",
            "/repos/test/sample/issues/5/comments",
            200,
            """
            [
              {"id":11,"body":"<!-- cade key=a -->","created_at":"2026-12-12T10:30:00Z","user":{"id":99,"login":"stranger"}},
              {"id":12,"body":"Text <!-- cade key=a -->","created_at":"2026-12-12T11:00:00Z","user":{"id":42,"login":"owner"}},
              {"id":13,"body":"<!-- cade key=b -->","created_at":"2026-12-12T11:30:00Z","user":{"id":99,"login":"stranger"}}
            ]
            """);
        var ct = TestContext.Current.CancellationToken;

        var own = await _host.FindCommentAsync(Repository, new IssueNumber(5), "<!-- cade key=a -->", Secrets, ct);
        var strangers = await _host.FindCommentAsync(Repository, new IssueNumber(5), "<!-- cade key=b -->", Secrets, ct);

        Assert.Equal(12L, own);
        Assert.Null(strangers);
        Assert.Single(_server.Requests, request => request.Path == "/user");
    }

    [Fact]
    public async Task Created_comment_returns_its_id()
    {
        _server.Answer(
            "POST",
            "/repos/test/sample/issues/5/comments",
            201,
            """{"id":77,"body":"Hello there","created_at":"2026-12-12T10:30:00Z","user":{"id":42,"login":"owner"}}""");

        var id = await _host.CreateCommentAsync(
            Repository, new IssueNumber(5), "Hello there", Secrets, TestContext.Current.CancellationToken);

        Assert.Equal(77L, id);
        Assert.Contains("Hello there", Assert.Single(_server.Requests).Body);
    }

    [Fact]
    public async Task Labels_are_added_in_one_request()
    {
        _server.Answer(
            "POST", "/repos/test/sample/issues/5/labels", 200, """[{"name":"agent:routine"},{"name":"agent:awaiting-owner"}]""");

        await _host.AddLabelsAsync(
            Repository,
            new IssueNumber(5),
            [WritableLabel.Routine, WritableLabel.AwaitingOwner],
            Secrets,
            TestContext.Current.CancellationToken);

        var request = Assert.Single(_server.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Contains("agent:routine", request.Body);
        Assert.Contains("agent:awaiting-owner", request.Body);
    }

    [Fact]
    public async Task Removing_a_label_that_is_not_there_succeeds()
    {
        _server.Answer(
            "DELETE", "/repos/test/sample/issues/5/labels/agent:awaiting-owner", 404, """{"message":"Label does not exist"}""");

        await _host.RemoveLabelsAsync(
            Repository, new IssueNumber(5), [WritableLabel.AwaitingOwner], Secrets, TestContext.Current.CancellationToken);

        var request = Assert.Single(_server.Requests);
        Assert.Equal("DELETE", request.Method);
        Assert.Equal("/repos/test/sample/issues/5/labels/agent:awaiting-owner", request.Path);
    }

    [Fact]
    public async Task Open_pull_request_is_found_by_head()
    {
        _server.Answer(
            "GET",
            "/repos/test/sample/pulls",
            200,
            """[{"number":9,"state":"open","html_url":"https://example.invalid/pull/9"}]""");

        var found = await _host.FindOpenPullRequestAsync(
            Repository, AgentBranch.Parse("agent/t1"), baseBranch: null, Secrets, TestContext.Current.CancellationToken);

        Assert.Equal(9, found?.Ref.Number);
        var query = QueryOf(Assert.Single(_server.Requests));
        Assert.Equal("test:agent/t1", query["head"]);
        Assert.Equal("open", query["state"]);
        Assert.Equal("100", query["per_page"]);
    }

    [Fact]
    public async Task Other_errors_escape()
    {
        _server.Answer("GET", "/repos/test/sample/issues", 500, """{"message":"Server Error"}""");

        await Assert.ThrowsAsync<TransientException>(
            () => _host.ListOpenIssuesAsync(Repository, "agent", Owner, Secrets, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Pull_request_state_carries_its_labels()
    {
        _server.Answer(
            "GET",
            "/repos/test/sample/pulls/9",
            200,
            """
            {"number":9,"state":"open","merged":false,"closed_at":null,"merged_at":null,
             "head":{"sha":"0123456789abcdef0123456789abcdef01234567"},
             "labels":[{"name":"agent:routine"},{"name":"agent:awaiting-owner"}]}
            """);

        var state = await _host.PullRequestSnapshotAsync(
            Repository, new PullRequestNumber(9), Secrets, TestContext.Current.CancellationToken);

        Assert.Equal(PullRequestState.Open, state.State);
        Assert.Equal(["agent:routine", "agent:awaiting-owner"], state.Labels);
    }

    [Fact]
    public async Task Pull_request_state_without_labels_has_none()
    {
        _server.Answer(
            "GET",
            "/repos/test/sample/pulls/9",
            200,
            """{"number":9,"state":"open","merged":false,"head":{"sha":"0123456789abcdef0123456789abcdef01234567"}}""");

        var state = await _host.PullRequestSnapshotAsync(
            Repository, new PullRequestNumber(9), Secrets, TestContext.Current.CancellationToken);

        Assert.Empty(state.Labels);
    }

    private static NameValueCollection QueryOf(StubRequest request) => HttpUtility.ParseQueryString(request.Query);
}
