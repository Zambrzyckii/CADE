using Cade.Domain;

namespace Cade.Panel.Api.ItemActions;

internal static class ItemActionKindNames
{
    private static readonly EnumNames<ItemActionKind> Table = new(new Dictionary<ItemActionKind, string>
    {
        [ItemActionKind.Merge] = "merge",
        [ItemActionKind.ClosePullRequest] = "close_pull_request",
        [ItemActionKind.CloseIssue] = "close_issue",
        [ItemActionKind.RejectFinding] = "reject_finding",
        [ItemActionKind.Comment] = "comment",
        [ItemActionKind.ChangeLabels] = "change_labels",
        [ItemActionKind.Start] = "start",
    });

    public static string Name(ItemActionKind kind) => Table.Name(kind);

    public static bool TryParse(string name, out ItemActionKind kind) => Table.TryParse(name, out kind);
}
