namespace Cade.Domain.Repositories.PullRequests;

public static class MergeDecisionNames
{
    private static readonly EnumNames<MergeDecision> Table = new(new Dictionary<MergeDecision, string>
    {
        [MergeDecision.MergedAsIs] = "merged_as_is",
        [MergeDecision.MergedAfterChanges] = "merged_after_changes",
        [MergeDecision.Closed] = "closed",
    });

    public static string Name(MergeDecision decision) => Table.Name(decision);

    public static MergeDecision Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out MergeDecision decision) => Table.TryParse(name, out decision);
}
