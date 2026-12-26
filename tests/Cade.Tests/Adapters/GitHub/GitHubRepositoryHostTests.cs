using Cade.Adapters.GitHub;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.GitHub;

public sealed class GitHubRepositoryHostTests
{
    private const string Token = "test-github-token";
    private const string HeadSha = "89abcdef0123456789abcdef0123456789abcdef";

    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, Token)]);

    private readonly GitHubRepositoryHost _host = new(Options.Create(new GitHubOptions()));

    [Fact]
    public void Clone_url_follows_the_template()
    {
        Assert.Equal("https://github.com/test/sample.git", _host.CloneUrl(Repository).Value);
    }

    [Fact]
    public void Push_target_uses_the_owner_and_the_token()
    {
        var target = _host.PushTarget(Repository, Secrets);

        Assert.Equal("https://github.com/test/sample.git", target.Url.Value);
        Assert.NotNull(target.Credentials);
        Assert.Equal("test", target.Credentials.Username);
        Assert.Equal(Token, target.Credentials.Password.Value);
    }

    [Fact]
    public void Push_target_text_hides_the_token()
    {
        var text = _host.PushTarget(Repository, Secrets).ToString();

        Assert.DoesNotContain(Token, text);
    }

    [Fact]
    public async Task Merged_pull_request_reads_as_merged()
    {
        var state = await ReadStateAsync("closed", merged: true);

        Assert.Equal(PullRequestState.Merged, state.State);
        Assert.Equal(HeadSha, state.HeadCommit.Value);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 10, 30, 0, TimeSpan.Zero), state.ChangedAt);
    }

    [Fact]
    public async Task Pull_request_closed_without_merge_reads_as_closed()
    {
        var state = await ReadStateAsync("closed", merged: false);

        Assert.Equal(PullRequestState.Closed, state.State);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 11, 0, 0, TimeSpan.Zero), state.ChangedAt);
    }

    [Fact]
    public async Task Open_pull_request_reads_as_open_with_no_change_time()
    {
        var state = await ReadStateAsync("open", merged: false);

        Assert.Equal(PullRequestState.Open, state.State);
        Assert.Null(state.ChangedAt);
    }

    [Fact]
    public async Task Identity_is_read_once_per_token()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var server = StubGitHubServer.Start();
        server.Answer("GET", "/user", 200, """{"id":42,"login":"owner"}""");
        server.Answer("GET", "/repos/test/sample/issues/5/comments", 200, "[]");
        var host = new GitHubRepositoryHost(Options.Create(new GitHubOptions { ApiBaseUrl = server.BaseAddress.ToString() }));
        var other = new SecretSet([new Secret(GitHubSecretKeys.Token, "other-github-token")]);

        var first = await host.IdentityAsync(Secrets, ct);
        var second = await host.IdentityAsync(Secrets, ct);
        await host.FindCommentAsync(Repository, new IssueNumber(5), "marker", Secrets, ct);
        await host.IdentityAsync(other, ct);

        Assert.Equal(new HostUser(42, "owner"), first);
        Assert.Equal(first, second);
        Assert.Equal(2, server.Requests.Count(request => request.Path == "/user"));
    }

    private static async Task<PullRequestSnapshot> ReadStateAsync(string state, bool merged)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var server = StubGitHubServer.Start();
        var closedAt = state == "closed" ? "\"2026-12-12T11:00:00Z\"" : "null";
        var mergedAt = merged ? "\"2026-12-12T10:30:00Z\"" : "null";
        server.Answer(
            "GET",
            "/repos/test/sample/pulls/7",
            200,
            $$"""
            {"number":7,"state":"{{state}}","merged":{{(merged ? "true" : "false")}},
             "closed_at":{{closedAt}},"merged_at":{{mergedAt}},"head":{"sha":"{{HeadSha}}"} }
            """);
        var host = new GitHubRepositoryHost(Options.Create(new GitHubOptions { ApiBaseUrl = server.BaseAddress.ToString() }));

        var result = await host.PullRequestSnapshotAsync(Repository, new PullRequestNumber(7), Secrets, ct);

        Assert.Equal("/repos/test/sample/pulls/7", Assert.Single(server.Requests).Path);
        return result;
    }
}
