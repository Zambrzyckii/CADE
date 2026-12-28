using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application.Outbox.Labels;

public sealed class ChangeLabelsHandlerTests
{
    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Claimed = RepositoryId.Parse("acme/widgets");
    private static readonly RepositoryItemId Item = new(Widgets, new IssueNumber(7));

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private readonly ChangeLabelsHandler _handler;

    public ChangeLabelsHandlerTests()
    {
        _items = new FakeItemHost(_host);
        _items.SetLabels(Widgets, "Bug", "trial/needs look");
        _handler = new ChangeLabelsHandler(_items);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private int Additions => _items.Calls(nameof(IItemHost.AddOwnerLabelsAsync));

    private int Removals => _items.Calls(nameof(IItemHost.RemoveOwnerLabelsAsync));

    private void Add(RepositoryItemState state) => _items.Add(
        Widgets,
        new RepositoryItemSnapshot(
            Number: Item.Number, Kind: RepositoryItemKind.Issue, State: state, Title: "A title", Body: "A text",
            Author: _host.TokenUser, Labels: ["trial/needs look"], CreatedAt: DateTimeOffset.UnixEpoch,
            ChangedAt: DateTimeOffset.UnixEpoch, ClosedAt: null, PullRequest: null));

    private Task<OutboxResult> ChangeAsync(string[] add, string[] remove)
    {
        var payload = new ChangeLabelsPayload(
            Item: Item, Add: [.. add.Select(OwnerLabel.Parse)], Remove: [.. remove.Select(OwnerLabel.Parse)]);
        var key = OutboxKeys.ForItem(Item, OutboxActionType.ChangeLabels, OutboxPurpose.For("form-a"));
        var claimed = Item with { Repository = Claimed };
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.ChangeLabels, IdempotencyKey: key,
            Payload: payload, Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null, Item: claimed);

        return _handler.ExecuteAsync(action, SecretSet.Empty, Ct);
    }

    [Fact]
    public async Task Labels_are_added_and_removed_in_the_spelling_of_the_repository()
    {
        Add(RepositoryItemState.Open);

        var result = await ChangeAsync(add: ["bug"], remove: ["Trial/Needs Look"]);

        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal(["Bug"], _host.LabelsOf(7));
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        Add(RepositoryItemState.Open);

        var first = await ChangeAsync(add: ["bug"], remove: ["Trial/Needs Look"]);
        var second = await ChangeAsync(add: ["bug"], remove: ["Trial/Needs Look"]);

        Assert.Equal(new OutboxResult.Done(), first);
        Assert.Equal(new OutboxResult.Done(), second);
        Assert.Equal(1, Additions);
        Assert.Equal(1, Removals);
    }

    [Fact]
    public async Task A_label_that_the_repository_does_not_have_is_refused()
    {
        Add(RepositoryItemState.Open);

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => ChangeAsync(add: ["nope"], remove: []));

        Assert.Equal(ItemRefusals.UnknownLabel("nope"), refused.Message);
        Assert.Equal(0, Additions);
        Assert.Equal(0, Removals);
    }

    [Fact]
    public async Task A_closed_item_takes_no_labels()
    {
        Add(RepositoryItemState.Closed);

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => ChangeAsync(add: ["bug"], remove: []));

        Assert.Equal(ItemRefusals.NotOpen, refused.Message);
    }
}
