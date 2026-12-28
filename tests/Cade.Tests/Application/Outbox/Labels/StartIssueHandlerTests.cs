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

public sealed class StartIssueHandlerTests
{
    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Claimed = RepositoryId.Parse("acme/widgets");

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private readonly StartIssueHandler _handler;

    public StartIssueHandlerTests()
    {
        _items = new FakeItemHost(_host);
        _handler = new StartIssueHandler(_items, _host);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private int Starts => _items.Calls(nameof(IItemHost.AddStartLabelAsync));

    private void Add(
        int number, RepositoryItemKind kind = RepositoryItemKind.Issue, RepositoryItemState state = RepositoryItemState.Open,
        HostUser? author = null, params string[] labels) => _items.Add(
        Widgets,
        new RepositoryItemSnapshot(
            Number: new IssueNumber(number), Kind: kind, State: state, Title: "A title", Body: "A text",
            Author: author ?? _host.TokenUser, Labels: labels, CreatedAt: DateTimeOffset.UnixEpoch,
            ChangedAt: DateTimeOffset.UnixEpoch, ClosedAt: null, PullRequest: null));

    private Task<OutboxResult> StartAsync(int number)
    {
        var item = new RepositoryItemId(Widgets, new IssueNumber(number));
        var key = OutboxKeys.ForItem(item, OutboxActionType.StartIssue, OutboxPurpose.For("form-a"));
        var claimed = item with { Repository = Claimed };
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.StartIssue, IdempotencyKey: key,
            Payload: new StartIssuePayload(item), Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null, Item: claimed);

        return _handler.ExecuteAsync(action, SecretSet.Empty, Ct);
    }

    [Fact]
    public async Task An_issue_of_the_owner_gets_the_label()
    {
        Add(7);

        var result = await StartAsync(7);

        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal(1, Starts);
        Assert.Equal(["agent"], _host.LabelsOf(7));
    }

    [Fact]
    public async Task An_issue_that_has_the_label_is_done()
    {
        Add(7, labels: "Agent");

        var result = await StartAsync(7);

        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal(0, Starts);
    }

    [Fact]
    public async Task An_issue_of_another_account_is_refused()
    {
        Add(7, author: new HostUser(Id: 2, Login: "other"));

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => StartAsync(7));

        Assert.Equal(ItemRefusals.OtherAccount, refused.Message);
        Assert.Equal(0, Starts);
    }

    [Fact]
    public async Task A_pull_request_and_a_closed_issue_are_refused()
    {
        Add(7, kind: RepositoryItemKind.PullRequest);
        Add(8, state: RepositoryItemState.Closed);

        var pullRequest = await Assert.ThrowsAsync<OutboxRefusedException>(() => StartAsync(7));
        var closed = await Assert.ThrowsAsync<OutboxRefusedException>(() => StartAsync(8));

        Assert.Equal(ItemRefusals.NotAnIssue, pullRequest.Message);
        Assert.Equal(ItemRefusals.NotOpen, closed.Message);
        Assert.Equal(0, Starts);
    }
}
