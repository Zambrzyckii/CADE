using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Outbox.PullRequests;

public sealed class MergePullRequestHandlerTests
{
    private const string BaseBranch = "main";

    private static readonly RepositoryId Widgets = RepositoryId.Parse("Acme/Widgets");
    private static readonly RepositoryId Claimed = RepositoryId.Parse("acme/widgets");
    private static readonly CommitId Head = CommitId.Parse("89abcdef0123456789abcdef0123456789abcdef");
    private static readonly CommitId OtherHead = CommitId.Parse("fedcba9876543210fedcba9876543210fedcba98");
    private static readonly HostUser Owner = new(Id: 1, Login: "owner");
    private static readonly PullRequestDetail Detail =
        new(Head: Head, HeadBranch: "feature", BaseBranch: BaseBranch, IsDraft: false);

    private readonly FakeRepositoryHost _host = new("unused");
    private readonly FakeItemHost _items;
    private readonly FixedStateLedger _deliveries = new();
    private readonly MergePullRequestHandler _handler;

    public MergePullRequestHandlerTests()
    {
        _items = new FakeItemHost(_host);
        _handler = new MergePullRequestHandler(_items, _host, _deliveries);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private int Merges => _items.Calls(nameof(IItemHost.MergePullRequestAsync));

    private static RepositoryItemSnapshot Open(int number) => new(
        Number: new IssueNumber(number), Kind: RepositoryItemKind.PullRequest, State: RepositoryItemState.Open,
        Title: "A title", Body: "A text", Author: Owner, Labels: [], CreatedAt: DateTimeOffset.UnixEpoch,
        ChangedAt: DateTimeOffset.UnixEpoch, ClosedAt: null, PullRequest: Detail);

    private void Add(RepositoryItemSnapshot item) => _items.Add(Widgets, item);

    private Task<OutboxResult> MergeAsync(int number)
    {
        var item = new RepositoryItemId(Widgets, new IssueNumber(number));
        var key = OutboxKeys.ForItem(item, OutboxActionType.MergePullRequest, OutboxPurpose.For("form-a"));
        var payload = new MergePullRequestPayload(item, Head, BaseBranch);
        var claimed = item with { Repository = Claimed };
        var action = new OutboxAction(
            Id: 1, TaskKey: null, Attempt: null, Seq: 1, Type: OutboxActionType.MergePullRequest, IdempotencyKey: key,
            Payload: payload, Tries: 0, MaxTries: 5, IssueKey: null, FindingKey: null, Item: claimed);

        return _handler.ExecuteAsync(action, SecretSet.Empty, Ct);
    }

    private async Task AssertRefusedAsync(int number, string sentence)
    {
        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => MergeAsync(number));

        Assert.Equal(sentence, refused.Message);
    }

    [Fact]
    public async Task An_open_pull_request_of_the_owner_is_merged_at_its_head()
    {
        Add(Open(7));
        _items.SetChecks(Head, CommitChecksStatus.Passed);

        var result = await MergeAsync(7);

        var merged = await _host.PullRequestSnapshotAsync(Widgets, new PullRequestNumber(7), SecretSet.Empty, Ct);
        Assert.Equal(new OutboxResult.Done(), result);
        Assert.Equal(1, Merges);
        Assert.Equal(PullRequestState.Merged, merged.State);
        Assert.Equal(Head, merged.HeadCommit);
    }

    [Fact]
    public async Task A_commit_without_a_check_is_merged()
    {
        Add(Open(7));
        _items.SetChecks(Head, CommitChecksStatus.None);

        await MergeAsync(7);

        Assert.Equal(1, Merges);
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        Add(Open(7));

        var first = await MergeAsync(7);
        var second = await MergeAsync(7);

        Assert.Equal(new OutboxResult.Done(), first);
        Assert.Equal(new OutboxResult.Done(), second);
        Assert.Equal(1, Merges);
    }

    [Fact]
    public async Task A_pull_request_that_was_merged_at_another_commit_or_closed_is_refused()
    {
        Add(Open(7) with { State = RepositoryItemState.Merged, PullRequest = Detail with { Head = OtherHead } });
        Add(Open(8) with { State = RepositoryItemState.Closed });

        await AssertRefusedAsync(7, ItemRefusals.NoLongerOpen);
        await AssertRefusedAsync(8, ItemRefusals.NoLongerOpen);
        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task A_pull_request_of_another_account_is_refused()
    {
        Add(Open(7) with { Author = Owner with { Id = 2 } });

        await AssertRefusedAsync(7, ItemRefusals.OtherAccount);
        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task A_draft_is_refused()
    {
        Add(Open(7) with { PullRequest = Detail with { IsDraft = true } });

        await AssertRefusedAsync(7, ItemRefusals.Draft);
        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task A_head_that_moved_is_refused()
    {
        Add(Open(7) with { PullRequest = Detail with { Head = OtherHead } });

        await AssertRefusedAsync(7, ItemRefusals.HeadMoved);
        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task A_base_that_changed_is_refused()
    {
        Add(Open(7) with { PullRequest = Detail with { BaseBranch = "release" } });

        await AssertRefusedAsync(7, ItemRefusals.BaseChanged);
        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task A_task_that_CADE_holds_is_refused()
    {
        Add(Open(7));

        foreach (var state in new[] { TaskState.Queued, TaskState.Delivering, TaskState.Reviewing })
        {
            _deliveries.State = state;
            await AssertRefusedAsync(7, ItemRefusals.CadeWorks);
        }

        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task Checks_that_failed_run_or_cannot_be_read_are_refused()
    {
        Add(Open(7));

        _items.SetChecks(Head, CommitChecksStatus.Failed);
        await AssertRefusedAsync(7, ItemRefusals.ChecksFailed);
        _items.SetChecks(Head, CommitChecksStatus.Running);
        await AssertRefusedAsync(7, ItemRefusals.ChecksRunning);
        _items.FailChecks(Head, "GitHub answered 403.");
        await AssertRefusedAsync(7, ItemRefusals.ChecksNotRead);

        Assert.Equal(0, Merges);
    }

    [Fact]
    public async Task A_refusal_of_GitHub_is_shown_with_its_words()
    {
        const string words = "Merge commits are not allowed on this repository.";
        Add(Open(7));
        _items.FailMerge(words);

        var refused = await Assert.ThrowsAsync<OutboxRefusedException>(() => MergeAsync(7));

        Assert.StartsWith(ItemRefusals.GitHubRefused, refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(words, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_issue_and_a_missing_item_are_refused()
    {
        Add(Open(7) with { Kind = RepositoryItemKind.Issue, PullRequest = null });

        await AssertRefusedAsync(7, ItemRefusals.NotAPullRequest);
        await AssertRefusedAsync(8, ItemRefusals.Gone);
        Assert.Equal(0, Merges);
    }
}
