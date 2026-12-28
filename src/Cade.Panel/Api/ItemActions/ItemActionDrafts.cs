using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Items;
using Cade.Application.Outbox.Labels;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Panel.Items;
using Cade.Domain.Repositories.Items;

namespace Cade.Panel.Api.ItemActions;

internal static class ItemActionDrafts
{
    private const string PullRequestChanged = "The pull request changed since the page showed it. Look at it again.";
    private const string NoLabelTicked = "Tick a label to add or to remove first.";

    public static OutboxActionType TypeOf(ItemActionKind kind) => kind switch
    {
        ItemActionKind.Merge => OutboxActionType.MergePullRequest,
        ItemActionKind.ClosePullRequest => OutboxActionType.ClosePullRequest,
        ItemActionKind.CloseIssue => OutboxActionType.CloseIssueSilently,
        ItemActionKind.RejectFinding => OutboxActionType.CloseIssueSilently,
        ItemActionKind.Comment => OutboxActionType.PostOwnerComment,
        ItemActionKind.ChangeLabels => OutboxActionType.ChangeLabels,
        ItemActionKind.Start => OutboxActionType.StartIssue,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of action."),
    };

    public static ItemActionDraft Of(ItemActionKind kind, SendActionDto body, CopiedItemDetail item)
    {
        var id = item.Item.Id;

        return kind switch
        {
            ItemActionKind.Merge => MergeOf(body, item.Item),
            ItemActionKind.ClosePullRequest => ReadyOf(kind, new ClosePullRequestPayload(id)),
            ItemActionKind.CloseIssue => ReadyOf(kind, new CloseIssueSilentlyPayload(id)),
            ItemActionKind.RejectFinding => ReadyOf(kind, new CloseIssueSilentlyPayload(id)),
            ItemActionKind.Comment => CommentOf(id, body.Text ?? ""),
            ItemActionKind.ChangeLabels => LabelsOf(body, item),
            ItemActionKind.Start => ReadyOf(kind, new StartIssuePayload(id)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind of action."),
        };
    }

    private static ItemActionDraft MergeOf(SendActionDto body, CopiedItem item)
    {
        if (item.PullRequest is not { } shown || body.Head != shown.Head.Value || body.BaseBranch != shown.BaseBranch)
        {
            return new ItemActionDraft.Refused(StatusCodes.Status409Conflict, PullRequestChanged);
        }

        return ReadyOf(ItemActionKind.Merge, new MergePullRequestPayload(item.Id, shown.Head, shown.BaseBranch));
    }

    private static ItemActionDraft.Ready ReadyOf(ItemActionKind kind, object payload) => new(TypeOf(kind), payload);

    private static ItemActionDraft CommentOf(RepositoryItemId item, string text) => OwnerCommentText.Compose(text) switch
    {
        CommandDraft.Ready ready => ReadyOf(ItemActionKind.Comment, new PostOwnerCommentPayload(item, ready.Comment)),
        CommandDraft.Refused refused => Wrong(refused.Reason),
        var other => throw new InvalidOperationException($"A comment cannot end as {other}."),
    };

    private static ItemActionDraft LabelsOf(SendActionDto body, CopiedItemDetail item)
    {
        var add = body.Add ?? [];
        var remove = body.Remove ?? [];
        if (add.Count == 0 && remove.Count == 0)
        {
            return Wrong(NoLabelTicked);
        }

        foreach (var name in add.Concat(remove))
        {
            if (RefusalOfLabel(name, item.RepositoryLabels) is { } refusal)
            {
                return Wrong(refusal);
            }
        }

        if (add.Intersect(remove, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } both)
        {
            return Wrong($"'{both}' cannot be added and removed at once.");
        }

        var payload = new ChangeLabelsPayload(
            Item: item.Item.Id, Add: [.. add.Select(OwnerLabel.Parse)], Remove: [.. remove.Select(OwnerLabel.Parse)]);
        return ReadyOf(ItemActionKind.ChangeLabels, payload);
    }

    private static ItemActionDraft.Refused Wrong(string error) => new(StatusCodes.Status400BadRequest, error);

    private static string? RefusalOfLabel(string? name, IReadOnlyList<string> known)
    {
        var said = name ?? "";
        if (!OwnerLabel.TryParse(said, out _, out _))
        {
            return $"'{said}' is no label that the page can change.";
        }

        return known.Contains(said, StringComparer.OrdinalIgnoreCase) ? null : ItemRefusals.UnknownLabel(said);
    }
}
