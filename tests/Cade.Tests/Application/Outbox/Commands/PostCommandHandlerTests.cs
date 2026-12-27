using Cade.Adapters.GitHub;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Dispatch;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks;
using Cade.Tests.Support.RepositoryHost;

namespace Cade.Tests.Application.Outbox.Commands;

public sealed class PostCommandHandlerTests
{
    private const string Key = "task/12/attempt/2/post_command/form-first";
    private const string GitHubToken = "test-github-token";

    private static readonly RepositoryId Repository = RepositoryId.Parse("acme/widgets");
    private static readonly SecretSet Secrets = new([new Secret(GitHubSecretKeys.Token, GitHubToken)]);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly PostCommandHandler _handler;

    public PostCommandHandlerTests() => _handler = new PostCommandHandler(_host);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static OutboxAction Command(string text) => new(
        Id: 1, TaskKey: new TaskKey(12), Attempt: 2, Seq: 1, Type: OutboxActionType.PostCommand, IdempotencyKey: Key,
        Payload: new PostCommandPayload(Repository, new IssueNumber(4), OwnerCommandKind.Answer, text), Tries: 0, MaxTries: 5,
        IssueKey: null, FindingKey: null);

    [Fact]
    public async Task A_command_is_posted_once()
    {
        var action = Command("Use the second file.");

        var first = await _handler.ExecuteAsync(action, Secrets, Ct);
        var second = await _handler.ExecuteAsync(action, Secrets, Ct);

        Assert.Equal([$"Use the second file.\n\n{CommandMarker.ForKey(Key)}"], _host.Comments(4));
        Assert.Equal(1, Assert.IsType<OutboxResult.CommentPosted>(first).CommentId);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task A_text_with_a_marker_or_a_secret_is_refused()
    {
        await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _handler.ExecuteAsync(Command($"Done. {OutboxMarker.Prefix} key=other -->"), Secrets, Ct));
        await Assert.ThrowsAsync<OutboxRefusedException>(
            () => _handler.ExecuteAsync(Command($"The token is {GitHubToken}."), Secrets, Ct));

        Assert.Empty(_host.Comments(4));
    }
}
