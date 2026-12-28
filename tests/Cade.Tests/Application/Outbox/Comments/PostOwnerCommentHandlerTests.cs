using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application.Outbox.Comments;

public sealed class PostOwnerCommentHandlerTests
{
    private const string Text = "Looks good.";

    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Claimed = RepositoryId.Parse("acme/widgets");
    private static readonly RepositoryItemId Item = new(Widgets, new IssueNumber(7));

    private static readonly string Key =
        OutboxKeys.ForItem(Item, OutboxActionType.PostOwnerComment, OutboxPurpose.For("form-a"));

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private readonly PostOwnerCommentHandler _handler;

    public PostOwnerCommentHandlerTests()
    {
        _items = new FakeItemHost(_host);
        _handler = new PostOwnerCommentHandler(_items, _host);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Add(RepositoryItemState state) => _items.Add(
        Widgets,
        new RepositoryItemSnapshot(
            Number: Item.Number, Kind: RepositoryItemKind.Issue, State: state, Title: "A title", Body: "A text",
            Author: _host.TokenUser, Labels: [], CreatedAt: DateTimeOffset.UnixEpoch, ChangedAt: DateTimeOffset.UnixEpoch,
            ClosedAt: null, PullRequest: null));

    private Task<OutboxResult> PostAsync(string text = Text)
    {
        var claimed = Item with { Repository = Claimed };
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.PostOwnerComment, IdempotencyKey: Key,
            Payload: new PostOwnerCommentPayload(Item, text), Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null,
            Item: claimed);

        return _handler.ExecuteAsync(action, SecretSet.Empty, Ct);
    }

    [Fact]
    public async Task A_comment_carries_the_text_and_the_marker_of_its_action()
    {
        Add(RepositoryItemState.Open);

        var result = await PostAsync();

        var comment = Assert.Single(_host.Comments(7));
        Assert.StartsWith(Text, comment, StringComparison.Ordinal);
        Assert.EndsWith(OutboxMarker.ForKey(Key), comment, StringComparison.Ordinal);
        Assert.Equal(new OutboxResult.CommentPosted(1), result);
    }

    [Fact]
    public async Task A_second_run_posts_nothing()
    {
        Add(RepositoryItemState.Open);

        var first = await PostAsync();
        _host.SetIssueState(7, IssueState.Closed);
        var second = await PostAsync();

        Assert.Equal(first, second);
        Assert.Single(_host.Comments(7));
    }

    [Fact]
    public async Task A_closed_item_takes_no_comment()
    {
        Add(RepositoryItemState.Closed);

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => PostAsync());

        Assert.Equal(ItemRefusals.NotOpen, refused.Message);
        Assert.Empty(_host.Comments(7));
    }

    [Fact]
    public async Task A_text_with_a_marker_is_refused_by_the_worker_too()
    {
        Add(RepositoryItemState.Open);

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => PostAsync($"{Text} {OutboxMarker.Prefix} -->"));

        Assert.Equal("Comment refused, it contains a CADE marker.", refused.Message);
        Assert.Empty(_host.Comments(7));
    }
}
