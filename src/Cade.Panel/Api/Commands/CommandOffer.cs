using Cade.Application.Delivery.PullRequests;
using Cade.Application.Intake.Commands;
using Cade.Application.Panel;
using Cade.Application.Panel.Commands;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Panel.Api.Commands;

internal static class CommandOffer
{
    private const string WaitingState = "waiting";
    private const string PostedState = "posted";
    private const string UnansweredState = "unanswered";
    private const string FailedState = "failed";

    // The poller looks once a minute. After this wait the form comes back, because the poller skips some comments silently.
    public static readonly TimeSpan PollerWait = TimeSpan.FromMinutes(3);

    public static IReadOnlyList<OwnerCommandKind> KindsOf(TaskRow task, DateTimeOffset now)
    {
        if (task.Issue is null)
        {
            return [];
        }

        var isRetryHeld = RetryFromOf(task, now) is not null;
        var taken = Enum.GetValues<OwnerCommandKind>().Where(kind => Takes(task, kind));

        return [.. taken.Where(kind => !isRetryHeld || kind != OwnerCommandKind.Retry)];
    }

    // Null for a task without an issue, which takes no command.
    public static CommandOfferDto? Of(TaskRow task, SentCommand? sent, DateTimeOffset now)
    {
        if (task.Issue is not { } issue)
        {
            return null;
        }

        var shown = sent is null ? null : ShownOf(task.Repository, sent, now);
        var isOnItsWay = IsOnItsWay(sent, now);

        return new CommandOfferDto(
            Attempt: task.Attempt,
            Takes: isOnItsWay ? [] : [.. KindsOf(task, now).Select(OwnerCommandKindNames.Name)],
            Number: NumberOf(task, issue).Value,
            Sent: shown,
            RetryFrom: RetryFromOf(task, now));
    }

    public static bool IsOnItsWay(SentCommand? sent, DateTimeOffset now) => sent switch
    {
        SentCommand.Waiting => true,
        SentCommand.Posted posted => now - posted.ChangedAt < PollerWait,
        _ => false,
    };

    public static IssueNumber NumberOf(TaskRow task, IssueNumber issue)
    {
        var link = task is { PullRequest: { } number, MergeState: { } state } ? new PullRequestLink(number, state) : null;

        return OwnerCommandKinds.ListeningNumber(task.State, issue, link) ?? issue;
    }

    private static DateTimeOffset? RetryFromOf(TaskRow task, DateTimeOffset now)
    {
        var isStopped = Takes(task, OwnerCommandKind.Retry) && task.StateReason == OwnerStop.Reason;
        var from = task.StateSince + OwnerStop.RetryWait;

        return isStopped && now < from ? from : null;
    }

    private static bool Takes(TaskRow task, OwnerCommandKind kind) => OwnerCommandKinds.Takes(
        kind: kind,
        state: task.State,
        pullRequestOpen: task.MergeState == PullRequestState.Open,
        splitOpen: task.HasOpenSplit);

    private static SentCommandDto ShownOf(RepositoryId repository, SentCommand sent, DateTimeOffset now) => sent switch
    {
        SentCommand.Waiting => Shown(sent, WaitingState, error: null, url: null),
        SentCommand.Posted posted => ShownPosted(repository, posted, now),
        SentCommand.NotSent notSent => Shown(sent, FailedState, error: notSent.Error, url: null),
        _ => throw new ArgumentOutOfRangeException(nameof(sent), sent, "Unknown sent command."),
    };

    private static SentCommandDto ShownPosted(RepositoryId repository, SentCommand.Posted posted, DateTimeOffset now)
    {
        var state = IsOnItsWay(posted, now) ? PostedState : UnansweredState;
        var url = GitHubLinks.CommentOf(repository, posted.Kind, posted.Number, posted.Comment);

        return Shown(posted, state, error: null, url);
    }

    private static SentCommandDto Shown(SentCommand sent, string state, string? error, string? url) => new(
        Kind: OwnerCommandKindNames.Name(sent.Kind),
        State: state,
        Since: sent.ChangedAt,
        Error: error,
        Url: url);
}
