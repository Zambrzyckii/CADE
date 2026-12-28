namespace Cade.Application.Outbox;

public enum OutboxActionType
{
    PushBranch,
    OpenPullRequest,
    AddLabels,
    RemoveLabels,
    PostComment,
    CreateIssue,
    CloseIssue,
    PostCommand,
    CloseIssueSilently,
    MergePullRequest,
    ClosePullRequest,
    PostOwnerComment,
    ChangeLabels,
    StartIssue,
}
