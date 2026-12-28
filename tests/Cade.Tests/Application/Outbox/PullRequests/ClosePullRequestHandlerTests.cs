using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Outbox.PullRequests;

public sealed class ClosePullRequestHandlerTests
{
    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Claimed = RepositoryId.Parse("acme/widgets");
    private static readonly CommitId Head = CommitId.Parse("89abcdef0123456789abcdef0123456789abcdef");

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private readonly FixedStateLedger _deliveries = new();
    private readonly ClosePullRequestHandler _handler;

    public ClosePullRequestHandlerTests()
    {
        _items = new FakeItemHost(_host);
        _handler = new ClosePullRequestHandler(_items, _deliveries);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private int Closes => _items.Calls(nameof(IItemHost.ClosePullRequestAsync));

    private void Add(int number, RepositoryItemState state)
    {
        var detail = new PullRequestDetail(Head: Head, HeadBranch: "feature", BaseBranch: "main", IsDraft: false);
        var item = new RepositoryItemSnapshot(
            Number: new IssueNumber(number), Kind: RepositoryItemKind.PullRequest, State: state, Title: "A title",
            Body: "A text", Author: new HostUser(Id: 2, Login: "other"), Labels: [], CreatedAt: DateTimeOffset.UnixEpoch,
            ChangedAt: DateTimeOffset.UnixEpoch, ClosedAt: null, PullRequest: detail);

        _items.Add(Widgets, item);
    }

    private Task<OutboxResult> CloseAsync(int number)
    {
        var item = new RepositoryItemId(Widgets, new IssueNumber(number));
        var key = OutboxKeys.ForItem(item, OutboxActionType.ClosePullRequest, OutboxPurpose.For("form-a"));
        var claimed = item with { Repository = Claimed };
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.ClosePullRequest, IdempotencyKey: key,
            Payload: new ClosePullRequestPayload(item), Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null, Item: claimed);

        return _handler.ExecuteAsync(action, SecretSet.Empty, Ct);
    }

    [Fact]
    public async Task An_open_pull_request_is_closed()
    {
        Add(7, RepositoryItemState.Open);

        var result = await CloseAsync(7);

        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal(1, Closes);
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        Add(7, RepositoryItemState.Open);

        var first = await CloseAsync(7);
        var second = await CloseAsync(7);

        Assert.Equal(new OutboxResult.Done(), first);
        Assert.Equal(new OutboxResult.Done(), second);
        Assert.Equal(1, Closes);
    }

    [Fact]
    public async Task A_merged_pull_request_and_a_held_task_are_refused()
    {
        Add(7, RepositoryItemState.Merged);
        Add(8, RepositoryItemState.Open);
        _deliveries.State = TaskState.Fixing;

        var merged = await Assert.ThrowsAsync<OutboxRefusedException>(() => CloseAsync(7));
        var held = await Assert.ThrowsAsync<OutboxRefusedException>(() => CloseAsync(8));

        Assert.Equal(ItemRefusals.AlreadyMerged, merged.Message);
        Assert.Equal(ItemRefusals.CadeWorks, held.Message);
        Assert.Equal(0, Closes);
    }
}
