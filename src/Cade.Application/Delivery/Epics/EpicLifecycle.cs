using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Ports.Tasks;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Delivery.Epics;

public sealed class EpicLifecycle(IDeliveryLedger ledger, IOutboxStore outbox, ILogger<MergeObserver> logger)
{
    internal static readonly OutboxPurpose ChildrenMergedPurpose = OutboxPurpose.For("children-merged");
    internal static readonly OutboxPurpose ChildrenUnopenedPurpose = OutboxPurpose.For("children-unopened");

    internal static OutboxPurpose ChildClosedPurpose(TaskId child) => OutboxPurpose.For("child-closed", child.Value);

    // The unopened comment goes last, because an action that fails for good skips the pending ones after it.
    public async Task ObserveAsync(CancellationToken ct)
    {
        foreach (var epic in await ledger.EpicsAsync(ct))
        {
            if (AllMerged(epic))
            {
                if (await EnqueueAsync(epic, CloseActionFor(epic), ct))
                {
                    Log.EpicMerged(logger, epic.Repository, epic.Issue.Value);
                }

                continue;
            }

            foreach (var child in epic.Children.Where(ClosedWithoutMerge))
            {
                if (await EnqueueAsync(epic, ChildClosedActionFor(epic, child), ct))
                {
                    Log.EpicChildClosed(logger, child.Id.Value, epic.Repository, epic.Issue.Value);
                }
            }

            if (epic.UnopenedChildren.Count > 0 && await EnqueueAsync(epic, UnopenedActionFor(epic), ct))
            {
                Log.EpicChildrenUnopened(logger, epic.UnopenedChildren.Count, epic.Repository, epic.Issue.Value);
            }
        }
    }

    private static bool AllMerged(EpicStatus epic)
    {
        if (epic.Children.Count != epic.ExpectedChildren)
        {
            return false;
        }

        return epic.Children.All(child => child.MergeState == PullRequestState.Merged);
    }

    // A closed child whose pull request reads open is undecided, because the observer records a merge later.
    private static bool ClosedWithoutMerge(ChildStatus child) =>
        child is { State: TaskState.Closed, MergeState: null or PullRequestState.Closed };

    private static PurposedOutboxAction CloseActionFor(EpicStatus epic) => new(
        OutboxActionType.CloseIssue,
        new CloseIssuePayload(
            epic.Repository, epic.Issue, $"Every issue of this epic is merged, {Listed(epic.Children)}."),
        ChildrenMergedPurpose);

    private static PurposedOutboxAction UnopenedActionFor(EpicStatus epic) => new(
        OutboxActionType.PostComment,
        new PostCommentPayload(epic.Repository, IssueTarget.Issue(epic.Issue.Value), UnopenedComment(epic)),
        ChildrenUnopenedPurpose);

    private static string UnopenedComment(EpicStatus epic)
    {
        var titles = string.Join('\n', epic.UnopenedChildren.Select(title => $"- {CommentText.InlineCode(title.Value)}"));
        return CommentBudget.Fit(room =>
            "CADE could not confirm that every issue of this split was opened. These are not confirmed.\n\n"
            + CommentText.Cut(titles, room)
            + "\n\nFirst look whether an issue with that title is already open. Open only the ones that do not exist, "
            + $"with the label agent and #{epic.Issue} under Parent. "
            + $"CADE closes this epic once it has exactly {epic.ExpectedChildren} issues and all of them are merged. "
            + "Otherwise close it yourself.");
    }

    private static PurposedOutboxAction ChildClosedActionFor(EpicStatus epic, ChildStatus child) => new(
        OutboxActionType.PostComment,
        new PostCommentPayload(
            epic.Repository,
            IssueTarget.Issue(epic.Issue.Value),
            $"Issue #{child.Issue} of this epic was closed without a merge. The epic stays open for you to decide."),
        ChildClosedPurpose(child.Id));

    // Needs at least two children, which every split has.
    private static string Listed(IReadOnlyList<ChildStatus> children)
    {
        var numbers = children.Select(child => $"#{child.Issue}").ToList();
        return $"{string.Join(", ", numbers.SkipLast(1))} and {numbers[^1]}";
    }

    private async Task<bool> EnqueueAsync(EpicStatus epic, PurposedOutboxAction action, CancellationToken ct)
    {
        var written = await outbox.EnqueueForTaskAsync(epic.Epic, epic.Attempt, TaskState.Closed, [action], ct);
        return written is OutboxWriteResult.Written { Count: > 0 };
    }
}
