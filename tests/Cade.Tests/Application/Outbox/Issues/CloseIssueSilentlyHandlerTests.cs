using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Items;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application.Outbox.Issues;

public sealed class CloseIssueSilentlyHandlerTests
{
    private static readonly RepositoryId Widgets = RepositoryId.Parse("acme/widgets");

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private readonly CloseIssueSilentlyHandler _handler;

    public CloseIssueSilentlyHandlerTests()
    {
        _items = new FakeItemHost(_host);
        _handler = new CloseIssueSilentlyHandler(_items, _host);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Add(int number, RepositoryItemKind kind) => _items.Add(
        Widgets,
        new RepositoryItemSnapshot(
            Number: new IssueNumber(number), Kind: kind, State: RepositoryItemState.Open, Title: "A title", Body: "A text",
            Author: new HostUser(Id: 7, Login: "owner"), Labels: [], CreatedAt: DateTimeOffset.UnixEpoch,
            ChangedAt: DateTimeOffset.UnixEpoch, ClosedAt: null, PullRequest: null));

    private Task<OutboxResult> CloseAsync(int number)
    {
        var item = new RepositoryItemId(Widgets, new IssueNumber(number));
        var key = OutboxKeys.ForItem(item, OutboxActionType.CloseIssueSilently, OutboxPurpose.For("form-a"));
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.CloseIssueSilently, IdempotencyKey: key,
            Payload: new CloseIssueSilentlyPayload(item), Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null, Item: item);

        return _handler.ExecuteAsync(action, SecretSet.Empty, Ct);
    }

    [Fact]
    public async Task An_open_issue_is_closed_without_a_comment()
    {
        Add(7, RepositoryItemKind.Issue);

        var result = await CloseAsync(7);

        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal([new IssueNumber(7)], _host.ClosedIssues);
        Assert.Equal(0, _host.Calls(nameof(IRepositoryHost.CreateCommentAsync)));
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        Add(7, RepositoryItemKind.Issue);

        var first = await CloseAsync(7);
        var second = await CloseAsync(7);

        Assert.Equal(new OutboxResult.Done(), first);
        Assert.Equal(new OutboxResult.Done(), second);
        Assert.Equal(1, _host.Calls(nameof(IRepositoryHost.CloseIssueAsync)));
    }

    [Fact]
    public async Task A_pull_request_and_a_missing_item_are_refused()
    {
        Add(7, RepositoryItemKind.PullRequest);

        var pullRequest = await Assert.ThrowsAsync<OutboxRefusedException>(() => CloseAsync(7));
        var missing = await Assert.ThrowsAsync<OutboxRefusedException>(() => CloseAsync(8));

        Assert.Equal(ItemRefusals.NotAnIssue, pullRequest.Message);
        Assert.Equal(ItemRefusals.Gone, missing.Message);
        Assert.Empty(_host.ClosedIssues);
    }
}
