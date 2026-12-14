using Cade.Adapters.GitHub;
using Cade.Application.Delivery;
using Cade.Application.Outbox;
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

    [Fact]
    public async Task Update_only_without_an_open_pull_request_is_refused_and_creates_nothing()
    {
        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _publisher.PublishAsync(Draft("first"), Secrets, Ct, updateOnly: true, number: 7));

        Assert.Equal("pull request #7 is no longer open, CADE did not open a new one", refused.Message);
        Assert.Empty(_host.Created);
    }

    [Fact]
    public async Task Update_only_without_a_known_number_refuses_without_the_number()
    {
        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _publisher.PublishAsync(Draft("first"), Secrets, Ct, updateOnly: true));

        Assert.Equal("the pull request is no longer open, CADE did not open a new one", refused.Message);
        Assert.Empty(_host.Created);
    }

    [Fact]
    public async Task Update_only_with_an_open_pull_request_updates_the_body()
    {
        var first = await _publisher.PublishAsync(Draft("first"), Secrets, Ct);
        var other = Draft("second");

        var second = await _publisher.PublishAsync(other, Secrets, Ct, updateOnly: true, number: first.Number);

        Assert.Equal(first, second);
        Assert.Single(_host.Created);
        Assert.Equal("second", _host.BodyOf(other.Head));
    }
}
