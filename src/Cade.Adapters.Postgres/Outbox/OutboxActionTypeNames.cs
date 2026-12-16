using Cade.Application.Outbox;

namespace Cade.Adapters.Postgres.Outbox;

internal static class OutboxActionTypeNames
{
    public static string ToDb(OutboxActionType type) => type switch
    {
        OutboxActionType.PushBranch => "push_branch",
        OutboxActionType.OpenPullRequest => "open_pull_request",
        OutboxActionType.AddLabels => "add_labels",
        OutboxActionType.RemoveLabels => "remove_labels",
        OutboxActionType.PostComment => "post_comment",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    public static OutboxActionType Parse(string value)
    {
        foreach (var type in Enum.GetValues<OutboxActionType>())
        {
            if (ToDb(type) == value)
            {
                return type;
            }
        }

        throw new InvalidOperationException($"Unknown outbox action type '{value}' in the database.");
    }
}
