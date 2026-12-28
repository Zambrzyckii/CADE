using Cade.Domain;

namespace Cade.Application.Outbox;

public static class OutboxActionTypeNames
{
    private static readonly EnumNames<OutboxActionType> Table = new(new Dictionary<OutboxActionType, string>
    {
        [OutboxActionType.PushBranch] = "push_branch",
        [OutboxActionType.OpenPullRequest] = "open_pull_request",
        [OutboxActionType.AddLabels] = "add_labels",
        [OutboxActionType.RemoveLabels] = "remove_labels",
        [OutboxActionType.PostComment] = "post_comment",
        [OutboxActionType.CreateIssue] = "create_issue",
        [OutboxActionType.CloseIssue] = "close_issue",
        [OutboxActionType.PostCommand] = "post_command",
        [OutboxActionType.CloseIssueSilently] = "close_issue_silently",
        [OutboxActionType.MergePullRequest] = "merge_pull_request",
        [OutboxActionType.ClosePullRequest] = "close_pull_request",
        [OutboxActionType.PostOwnerComment] = "post_owner_comment",
        [OutboxActionType.ChangeLabels] = "change_labels",
        [OutboxActionType.StartIssue] = "start_issue",
    });

    public static string Name(OutboxActionType type) => Table.Name(type);

    public static OutboxActionType Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out OutboxActionType type) => Table.TryParse(name, out type);
}
