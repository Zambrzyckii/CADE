using System.Web;
using Cade.Adapters.GitHub;
using Cade.Application.Delivery.PullRequests;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Issues;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Tests.Support;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application;

public sealed class PullRequestPublisherTests
{
    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, "test-github-token")]);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly PullRequestPublisher _publisher;

    public PullRequestPublisherTests() => _publisher = new PullRequestPublisher(_host);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static PullRequestDraft Draft(string body) => new(
        RepositoryId.Parse("test/sample"),
        AgentBranch.Parse("agent/sample"),
        BranchName.Parse("main"),
        TaskTitle.Parse("Add a sample thing"),
        body);

    [Fact]
    public async Task First_publish_creates_the_pull_request()
    {
        var reference = await _publisher.OpenAsync(Draft("first"), Secrets, Ct);

        Assert.Equal(new PullRequestRef(1, new Uri("https://example.invalid/pr/1")), reference);
        Assert.Single(_host.Created);
    }

    [Fact]
    public async Task Second_publish_updates_the_body_instead_of_creating()
    {
        var first = await _publisher.OpenAsync(Draft("first"), Secrets, Ct);
        var other = Draft("second");

        var second = await _publisher.OpenAsync(other, Secrets, Ct);

        Assert.Equal(first, second);
        Assert.Single(_host.Created);
        Assert.Single(_host.Updated);
        Assert.Equal("second", _host.BodyOf(other.Head));
    }

    [Fact]
    public async Task Same_body_is_not_updated_again()
    {
        await _publisher.OpenAsync(Draft("first"), Secrets, Ct);

        await _publisher.OpenAsync(Draft("first"), Secrets, Ct);

        Assert.Single(_host.Created);
        Assert.Empty(_host.Updated);
    }

    [Fact]
    public async Task Update_only_without_an_open_pull_request_is_refused_and_creates_nothing()
    {
        var refused = await Assert.ThrowsAsync<StateChangedException>(
            () => _publisher.UpdateAsync(Draft("first"), 7, Secrets, Ct));

        Assert.Equal("pull request #7 is no longer open, CADE did not open a new one", refused.Message);
        Assert.Empty(_host.Created);
    }

    [Fact]
    public async Task Update_only_with_an_open_pull_request_updates_the_body()
    {
        var first = await _publisher.OpenAsync(Draft("first"), Secrets, Ct);
        var other = Draft("second");

        var second = await _publisher.UpdateAsync(other, first.Number, Secrets, Ct);

        Assert.Equal(first, second);
        Assert.Single(_host.Created);
        Assert.Equal("second", _host.BodyOf(other.Head));
    }

    [Fact]
    public async Task One_finder_serves_publisher_and_resolver()
    {
        await using var server = StubGitHubServer.Start();
        server.Answer(
            "GET",
            "/repos/test/sample/pulls",
            200,
            """[{"number":9,"html_url":"https://example.invalid/pull/9","body":"first"}]""");
        var host = new GitHubRepositoryHost(Options.Create(new GitHubOptions { ApiBaseUrl = server.BaseAddress.ToString() }));
        var draft = Draft("first");

        var published = await new PullRequestPublisher(host).OpenAsync(draft, Secrets, Ct);
        var resolved = await new IssueTargetResolver(host).NumberOfAsync(
            draft.Repository, IssueTarget.PullRequestFor(draft.Head), Secrets, Ct);

        Assert.Equal(new PullRequestRef(9, new Uri("https://example.invalid/pull/9")), published);
        Assert.Equal(new IssueNumber(9), resolved);
        var queries = server.Requests.Select(request => HttpUtility.ParseQueryString(request.Query)).ToList();
        Assert.Equal(["test:agent/sample", "test:agent/sample"], queries.Select(query => query["head"]));
        Assert.Equal(["main", null], queries.Select(query => query["base"]));
    }
}
