using Cade.Application.Intake.Labels;
using Cade.Application.Outbox;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Panel;
using Cade.Application.Panel.Items;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Panel.Api.ItemActions;

internal static class ItemOffer
{
    private const string WaitingState = "waiting";
    private const string DoneState = "done";
    private const string FailedState = "failed";

    public static readonly TimeSpan SentShownFor = TimeSpan.FromHours(1);

    public static IReadOnlyList<ItemActionKind> KindsOf(CopiedItem item, TaskRow? task, SentItemAction? sent)
    {
        if (item.State != RepositoryItemState.Open || sent is SentItemAction.Waiting)
        {
            return [];
        }

        var kinds = item.Kind == RepositoryItemKind.PullRequest ? OfPullRequest(item, task) : OfIssue(item);
        if (task?.State != TaskState.AwaitingAnswer)
        {
            return kinds;
        }

        return [.. kinds.Where(kind => kind != ItemActionKind.Comment)];
    }

    public static ItemHold? HoldOf(CopiedItem item, TaskRow? task)
    {
        if (item.State != RepositoryItemState.Open)
        {
            return null;
        }

        return item.Kind == RepositoryItemKind.PullRequest ? HoldOfPullRequest(item, task) : HoldOfIssue(item);
    }

    public static ItemOfferDto Of(
        CopiedItem item, TaskRow? task, OpenMergeDecision? decision, SentItemAction? sent, DateTimeOffset now)
    {
        var shown = IsShown(sent, now) ? sent : null;
        var hold = HoldOf(item, task);

        return new ItemOfferDto(
            Repository: item.Id.Repository.Value,
            Number: item.Id.Number.Value,
            Kind: RepositoryItemKindNames.Name(item.Kind),
            Title: item.Title,
            Finding: item.IsFinding,
            Takes: [.. KindsOf(item, task, shown).Select(ItemActionKindNames.Name)],
            Hold: hold is { } held ? ItemHoldNames.Name(held) : null,
            Merge: MergeOf(item, decision),
            Sent: shown is null ? null : SentOf(item, shown));
    }

    private static List<ItemActionKind> OfPullRequest(CopiedItem item, TaskRow? task)
    {
        List<ItemActionKind> kinds = [];
        if (HoldOfPullRequest(item, task) is null)
        {
            kinds.Add(ItemActionKind.Merge);
        }

        if (!PullRequestHolds.HeldByCade(task?.State))
        {
            kinds.Add(ItemActionKind.ClosePullRequest);
        }

        kinds.AddRange([ItemActionKind.Comment, ItemActionKind.ChangeLabels]);
        return kinds;
    }

    private static List<ItemActionKind> OfIssue(CopiedItem item)
    {
        var isWaitingFinding = item is { HasOpenFinding: true, Task: null } && !HasStartLabel(item);
        if (isWaitingFinding)
        {
            return [ItemActionKind.Start, ItemActionKind.RejectFinding, ItemActionKind.Comment, ItemActionKind.ChangeLabels];
        }

        var takesStart = item is { Task: null, ByOwner: true } && !HasStartLabel(item);
        List<ItemActionKind> kinds = [ItemActionKind.CloseIssue, ItemActionKind.Comment, ItemActionKind.ChangeLabels];
        return takesStart ? [ItemActionKind.Start, .. kinds] : kinds;
    }

    private static ItemHold? HoldOfPullRequest(CopiedItem item, TaskRow? task)
    {
        if (PullRequestHolds.HeldByCade(task?.State))
        {
            return ItemHold.CadeWorks;
        }

        if (!item.ByOwner)
        {
            return ItemHold.OtherAccount;
        }

        if (item.PullRequest is { IsDraft: true })
        {
            return ItemHold.Draft;
        }

        return item.Checks switch
        {
            CommitChecksStatus.None => null,
            CommitChecksStatus.Passed => null,
            CommitChecksStatus.Running => ItemHold.ChecksRunning,
            CommitChecksStatus.Failed => ItemHold.ChecksFailed,
            null => ItemHold.ChecksNotRead,
            _ => throw new ArgumentOutOfRangeException(nameof(item), item.Checks, "Unknown checks status."),
        };
    }

    private static ItemHold? HoldOfIssue(CopiedItem item)
    {
        if (item.Task is not null)
        {
            return null;
        }

        if (HasStartLabel(item))
        {
            return ItemHold.Labelled;
        }

        return item.ByOwner ? null : ItemHold.OtherAccount;
    }

    private static bool HasStartLabel(CopiedItem item) =>
        item.Labels.Contains(AgentLabels.Start, StringComparer.OrdinalIgnoreCase);

    private static bool IsShown(SentItemAction? sent, DateTimeOffset now) => sent switch
    {
        null => false,
        SentItemAction.Waiting => true,
        _ => now - sent.ChangedAt <= SentShownFor,
    };

    private static MergeFactsDto? MergeOf(CopiedItem item, OpenMergeDecision? decision)
    {
        if (item.State != RepositoryItemState.Open || item.PullRequest is not { } pullRequest)
        {
            return null;
        }

        bool? readThisCommit = decision?.ReviewedHead is { } read ? read == pullRequest.Head.Value : null;

        return new MergeFactsDto(
            Head: pullRequest.Head.Value,
            BaseBranch: pullRequest.BaseBranch,
            Checks: item.Checks is { } checks ? CommitChecksStatusNames.Name(checks) : null,
            Gate: decision?.Category,
            ReviewReasons: decision?.ReviewReasons ?? [],
            ReadThisCommit: readThisCommit,
            ChangesUrl: GitHubLinks.ChangesOf(item.Id.Repository, item.Id.Number));
    }

    private static SentItemActionDto SentOf(CopiedItem item, SentItemAction sent) => sent switch
    {
        SentItemAction.Waiting => Shown(item, sent, WaitingState, error: null, url: null),
        SentItemAction.Done done => Shown(item, sent, DoneState, error: null, url: UrlOf(item, done)),
        SentItemAction.Failed failed => Shown(item, sent, FailedState, error: failed.Error, url: null),
        _ => throw new ArgumentOutOfRangeException(nameof(sent), sent, "Unknown sent action."),
    };

    private static SentItemActionDto Shown(CopiedItem item, SentItemAction sent, string state, string? error, string? url) => new(
        Kind: ItemActionKindNames.Name(KindOf(sent.Type, item.IsFinding)),
        State: state,
        Since: sent.ChangedAt,
        Error: error,
        Url: url);

    private static string UrlOf(CopiedItem item, SentItemAction.Done done) => done.Comment is { } comment
        ? GitHubLinks.ItemCommentOf(item.Id.Repository, item.Kind, item.Id.Number, comment)
        : GitHubLinks.ItemOf(item.Id.Repository, item.Kind, item.Id.Number);

    private static ItemActionKind KindOf(OutboxActionType type, bool isFinding) => type switch
    {
        OutboxActionType.MergePullRequest => ItemActionKind.Merge,
        OutboxActionType.ClosePullRequest => ItemActionKind.ClosePullRequest,
        OutboxActionType.CloseIssueSilently => isFinding ? ItemActionKind.RejectFinding : ItemActionKind.CloseIssue,
        OutboxActionType.PostOwnerComment => ItemActionKind.Comment,
        OutboxActionType.ChangeLabels => ItemActionKind.ChangeLabels,
        OutboxActionType.StartIssue => ItemActionKind.Start,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No action of an item has this type."),
    };
}
