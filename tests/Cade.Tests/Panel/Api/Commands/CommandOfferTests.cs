using Cade.Application.Intake.Commands;
using Cade.Application.Panel;
using Cade.Application.Panel.Commands;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Commands;

namespace Cade.Tests.Panel.Api.Commands;

public sealed class CommandOfferTests
{
    private const int Issue = 12;
    private const int PullRequest = 78;

    private static readonly DateTimeOffset Since =
        new(year: 2026, month: 12, day: 27, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero);

    [Theory]
    [InlineData(TaskState.AwaitingAnswer, null, false, "answer")]
    [InlineData(TaskState.NeedsHuman, null, false, "retry")]
    [InlineData(TaskState.Delivered, PullRequestState.Open, false, "fix")]
    [InlineData(TaskState.Delivered, PullRequestState.Merged, false, "")]
    [InlineData(TaskState.AwaitingDecision, null, true, "approve reject")]
    [InlineData(TaskState.AwaitingDecision, null, false, "")]
    [InlineData(TaskState.Running, null, false, "")]
    public void A_state_offers_what_the_design_names(TaskState state, PullRequestState? merge, bool splitOpen, string kinds)
    {
        var row = Row(state, reason: "the checks failed", merge: merge, splitOpen: splitOpen);

        var offered = CommandOffer.KindsOf(row, Since);

        Assert.Equal(kinds, string.Join(' ', offered.Select(OwnerCommandKindNames.Name)));
    }

    [Fact]
    public void A_task_without_an_issue_gets_no_offer()
    {
        var row = Row(TaskState.AwaitingAnswer, issue: null);

        Assert.Null(CommandOffer.Of(row, sent: null, Since));
        Assert.Empty(CommandOffer.KindsOf(row, Since));
    }

    [Fact]
    public void A_retry_waits_a_minute_after_a_stop()
    {
        var row = Row(TaskState.NeedsHuman, reason: OwnerStop.Reason);
        var early = Since.AddSeconds(59);
        var late = Since.AddSeconds(60);

        var held = CommandOffer.Of(row, sent: null, early)!;
        var offered = CommandOffer.Of(row, sent: null, late)!;

        Assert.Empty(CommandOffer.KindsOf(row, early));
        Assert.Empty(held.Takes);
        Assert.Equal(Since.AddMinutes(1), held.RetryFrom);
        Assert.Equal(["retry"], offered.Takes);
        Assert.Null(offered.RetryFrom);
    }

    [Fact]
    public void A_sent_command_hides_the_form_until_the_poller_had_its_time()
    {
        var row = Row(TaskState.NeedsHuman, reason: OwnerStop.Reason);
        var now = Since.AddHours(1);
        var kind = OwnerCommandKind.Retry;
        var number = new IssueNumber(Issue);

        var waiting = Offered(row, new SentCommand.Waiting(kind, number, now), now);
        var posted = Offered(row, new SentCommand.Posted(kind, number, now - new TimeSpan(0, 2, 59), Comment: 5), now);
        var unanswered = Offered(row, new SentCommand.Posted(kind, number, now.AddMinutes(-3), Comment: 5), now);
        var failed = Offered(row, new SentCommand.NotSent(kind, number, now, "the repository is gone"), now);

        const string link = "https://github.com/test/sample/issues/12#issuecomment-5";
        Assert.Equal(("waiting", null, null), (waiting.Sent!.State, waiting.Sent.Url, waiting.Sent.Error));
        Assert.Empty(waiting.Takes);
        Assert.Equal(("posted", link), (posted.Sent!.State, posted.Sent.Url));
        Assert.Empty(posted.Takes);
        Assert.Equal(("unanswered", link), (unanswered.Sent!.State, unanswered.Sent.Url));
        Assert.Equal(["retry"], unanswered.Takes);
        Assert.Equal(("failed", "the repository is gone"), (failed.Sent!.State, failed.Sent.Error));
        Assert.Equal(["retry"], failed.Takes);
    }

    [Fact]
    public void A_fix_goes_to_the_pull_request()
    {
        var row = Row(TaskState.Delivered, merge: PullRequestState.Open);
        var sent = new SentCommand.Posted(OwnerCommandKind.Fix, new IssueNumber(PullRequest), Since, Comment: 5);

        var offer = Offered(row, sent, Since);

        Assert.Equal(PullRequest, offer.Number);
        Assert.Contains("/pull/78#issuecomment-", offer.Sent!.Url, StringComparison.Ordinal);
    }

    private static CommandOfferDto Offered(TaskRow row, SentCommand sent, DateTimeOffset now) =>
        CommandOffer.Of(row, sent, now)!;

    private static TaskRow Row(
        TaskState state, string? reason = null, PullRequestState? merge = null, bool splitOpen = false,
        int? issue = Issue) => new(
        Key: new TaskKey(1),
        Id: TaskId.Parse("sample"),
        Repository: RepositoryId.Parse("test/sample"),
        Title: "Add a sample thing",
        Issue: issue is { } number ? new IssueNumber(number) : null,
        Kind: TaskKind.Chore,
        State: state,
        StateReason: reason,
        MergeState: merge,
        Attempt: 2,
        PullRequest: merge is null ? null : new PullRequestNumber(PullRequest),
        Runs: 1,
        CostUsd: 0,
        CreatedAt: Since,
        StateSince: Since,
        HasLiveLease: false,
        HasOpenSplit: splitOpen,
        NewestRunKind: null,
        NewestRunFailedChecks: false,
        NewestRunApproval: null);
}
