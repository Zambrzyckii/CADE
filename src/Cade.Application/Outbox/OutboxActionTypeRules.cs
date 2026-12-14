namespace Cade.Application.Outbox;

public static class OutboxActionTypeRules
{
    extension(OutboxActionType type)
    {
        public string KeyName => type switch
        {
            OutboxActionType.PushBranch => "push_branch",
            OutboxActionType.OpenPullRequest => "open_pull_request",
            OutboxActionType.AddLabels => "add_labels",
            OutboxActionType.RemoveLabels => "remove_labels",
            OutboxActionType.PostComment => "post_comment",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
    }
}
