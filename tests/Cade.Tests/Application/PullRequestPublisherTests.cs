using Cade.Adapters.GitHub;
using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Tests.Support;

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
        var reference = await _publisher.PublishAsync(Draft("first"), Secrets, Ct);

        Assert.Equal(new PullRequestRef(1, new Uri("https://example.invalid/pr/1")), reference);
        Assert.Single(_host.Created);
    }

    [Fact]
    public async Task Second_publish_updates_the_body_instead_of_creating()
    {
        var first = await _publisher.PublishAsync(Draft("first"), Secrets, Ct);
        var other = Draft("second");

        var second = await _publisher.PublishAsync(other, Secrets, Ct);

        Assert.Equal(first, second);
        Assert.Single(_host.Created);
        Assert.Single(_host.Updated);
        Assert.Equal("second", _host.BodyOf(other.Head));
    }

    [Fact]
    public async Task Same_body_is_not_updated_again()
    {
        await _publisher.PublishAsync(Draft("first"), Secrets, Ct);

        await _publisher.PublishAsync(Draft("first"), Secrets, Ct);

        Assert.Single(_host.Created);
        Assert.Empty(_host.Updated);
    }
}
