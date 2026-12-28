using Cade.Application.Outbox;
using Cade.Application.Panel;
using Cade.Application.Panel.Items;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.ItemActions;

namespace Cade.Tests.Panel.Api.ItemActions;

public sealed class ItemOfferTests
{
    private static readonly DateTimeOffset Noon =
        new(year: 2026, month: 12, day: 28, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);
    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    [Theory]
    [InlineData(CommitChecksStatus.Passed)]
    [InlineData(CommitChecksStatus.None)]
    public void A_pull_request_of_the_owner_takes_a_merge_with_passed_or_no_checks(CommitChecksStatus checks)
    {
        var item = PullRequest() with { Checks = checks };

        Assert.Equal("merge close_pull_request comment change_labels", TakenBy(item));
        Assert.Null(ItemOffer.HoldOf(item, task: null));
    }

    [Fact]
    public void A_pull_request_is_held_by_its_first_reason()
    {
        var passed = PullRequest();
        var draft = passed.PullRequest! with { IsDraft = true };
        var foreignDraft = passed with { ByOwner = false, PullRequest = draft, Checks = CommitChecksStatus.Failed };
        (CopiedItem Item, TaskRow? Task, ItemHold Hold)[] cases =
        [
            (foreignDraft with { Task = new TaskKey(1) }, Row(TaskState.Delivering), ItemHold.CadeWorks),
            (foreignDraft, null, ItemHold.OtherAccount),
            (foreignDraft with { ByOwner = true }, null, ItemHold.Draft),
            (passed with { Checks = CommitChecksStatus.Failed }, null, ItemHold.ChecksFailed),
            (passed with { Checks = CommitChecksStatus.Running }, null, ItemHold.ChecksRunning),
            (passed with { Checks = null }, null, ItemHold.ChecksNotRead),
        ];

        foreach (var (item, task, hold) in cases)
        {
            var kinds = ItemOffer.KindsOf(item, task, sent: null);

            Assert.Equal(hold, ItemOffer.HoldOf(item, task));
            Assert.DoesNotContain(ItemActionKind.Merge, kinds);
            Assert.Equal(hold != ItemHold.CadeWorks, kinds.Contains(ItemActionKind.ClosePullRequest));
        }
    }

    [Fact]
    public void An_open_finding_takes_start_and_reject()
    {
        Assert.Equal("start reject_finding comment change_labels", TakenBy(Finding()));
    }

    [Fact]
    public void A_finding_with_the_label_or_with_an_answer_takes_no_reject()
    {
        var labelled = Finding() with { Labels = ["Agent"] };
        var answered = Finding() with { HasOpenFinding = false };

        Assert.Equal("close_issue comment change_labels", TakenBy(labelled));
        Assert.Equal(ItemHold.Labelled, ItemOffer.HoldOf(labelled, task: null));
        Assert.Equal("start close_issue comment change_labels", TakenBy(answered));
    }

    [Fact]
    public void An_issue_of_the_owner_without_a_task_takes_start()
    {
        Assert.Equal("start close_issue comment change_labels", TakenBy(Issue()));
        Assert.Null(ItemOffer.HoldOf(Issue(), task: null));
    }

    [Fact]
    public void An_issue_with_the_label_or_of_another_account_takes_no_start()
    {
        var labelled = Issue() with { Labels = ["Agent"] };
        var foreign = Issue() with { ByOwner = false };

        Assert.Equal("close_issue comment change_labels", TakenBy(labelled));
        Assert.Equal("close_issue comment change_labels", TakenBy(foreign));
        Assert.Equal(ItemHold.Labelled, ItemOffer.HoldOf(labelled, task: null));
        Assert.Equal(ItemHold.OtherAccount, ItemOffer.HoldOf(foreign, task: null));
    }

    [Fact]
    public void An_issue_whose_task_waits_for_an_answer_takes_no_comment()
    {
        var item = Issue() with { Task = new TaskKey(1) };

        Assert.Equal("close_issue change_labels", TakenBy(item, Row(TaskState.AwaitingAnswer)));
    }

    [Fact]
    public void A_closed_item_and_an_item_with_a_waiting_action_take_nothing()
    {
        var closed = Issue() with { State = RepositoryItemState.Closed };
        var waiting = new SentItemAction.Waiting(OutboxActionType.CloseIssueSilently, Noon);

        Assert.Empty(ItemOffer.KindsOf(closed, task: null, sent: null));
        Assert.Empty(ItemOffer.KindsOf(Issue(), task: null, waiting));
    }

    [Fact]
    public void A_sent_action_is_shown_for_an_hour()
    {
        var failed = new SentItemAction.Failed(OutboxActionType.CloseIssueSilently, Noon, "It is no longer open.");

        var early = ItemOffer.Of(Issue(), task: null, decision: null, failed, Noon.AddMinutes(59));
        var late = ItemOffer.Of(Issue(), task: null, decision: null, failed, Noon.AddMinutes(61));

        Assert.NotNull(early.Sent);
        Assert.Null(late.Sent);
        Assert.Equal(["start", "close_issue", "comment", "change_labels"], early.Takes);
        Assert.Equal(early.Takes, late.Takes);
    }

    private static string TakenBy(CopiedItem item, TaskRow? task = null) =>
        string.Join(' ', ItemOffer.KindsOf(item, task, sent: null).Select(ItemActionKindNames.Name));

    private static CopiedItem Issue() => new(
        Id: new RepositoryItemId(Repository, new IssueNumber(12)), Kind: RepositoryItemKind.Issue,
        State: RepositoryItemState.Open, Title: "A title", Author: new HostUser(Id: 7, Login: "owner"), ByOwner: true,
        Labels: [], ChangedAt: Noon, PullRequest: null, Checks: null, Task: null, IsFinding: false, HasOpenFinding: false);

    private static CopiedItem Finding() => Issue() with { IsFinding = true, HasOpenFinding = true };

    private static CopiedItem PullRequest() => Issue() with
    {
        Kind = RepositoryItemKind.PullRequest,
        PullRequest = new PullRequestDetail(
            Head: CommitId.Parse(new string('a', 40)), HeadBranch: "fix/a", BaseBranch: "main", IsDraft: false),
        Checks = CommitChecksStatus.Passed,
    };

    private static TaskRow Row(TaskState state) => new(
        Key: new TaskKey(1), Id: TaskId.Parse("sample"), Repository: Repository, Title: "sample", Issue: null,
        Kind: TaskKind.Chore, State: state, StateReason: null, MergeState: null, Attempt: 1, PullRequest: null, Runs: 0,
        CostUsd: 0, CreatedAt: Noon, StateSince: Noon, HasLiveLease: false, HasOpenSplit: false, NewestRunKind: null,
        NewestRunFailedChecks: false, NewestRunApproval: null);
}
