using System.Net;
using System.Text;
using Cade.Adapters.GitHub;
using Cade.Domain.Repositories;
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

        Assert.Equal(PullRequestStatus.Merged, state.Status);
        Assert.Equal(HeadSha, state.Head.Value);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 10, 30, 0, TimeSpan.Zero), state.ChangedAt);
    }

    [Fact]
    public async Task Pull_request_closed_without_merge_reads_as_closed()
    {
        var state = await ReadStateAsync("closed", merged: false);

        Assert.Equal(PullRequestStatus.Closed, state.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 11, 0, 0, TimeSpan.Zero), state.ChangedAt);
    }

    [Fact]
    public async Task Open_pull_request_reads_as_open_with_no_change_time()
    {
        var state = await ReadStateAsync("open", merged: false);

        Assert.Equal(PullRequestStatus.Open, state.Status);
        Assert.Null(state.ChangedAt);
    }

    private static async Task<PullRequestState> ReadStateAsync(string state, bool merged)
    {
        var ct = TestContext.Current.CancellationToken;
        using var listener = new HttpListener();
        var port = FreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var served = Task.Run(
            async () =>
            {
                var context = await listener.GetContextAsync();
                var closedAt = state == "closed" ? "\"2026-12-12T11:00:00Z\"" : "null";
                var mergedAt = merged ? "\"2026-12-12T10:30:00Z\"" : "null";
                var json = $$"""
                    {"number":7,"state":"{{state}}","merged":{{(merged ? "true" : "false")}},
                     "closed_at":{{closedAt}},"merged_at":{{mergedAt}},"head":{"sha":"{{HeadSha}}"} }
                    """;
                var bytes = Encoding.UTF8.GetBytes(json);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes, ct);
                context.Response.Close();
                return context.Request.Url!.AbsolutePath;
            },
            ct);
        var host = new GitHubRepositoryHost(Options.Create(new GitHubOptions { ApiBaseUrl = $"http://127.0.0.1:{port}/" }));

        var result = await host.GetPullRequestStateAsync(Repository, 7, Secrets, ct);

        Assert.EndsWith("/repos/test/sample/pulls/7", await served);
        return result;
    }

    private static int FreePort()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
