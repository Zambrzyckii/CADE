namespace Cade.Adapters.Postgres.Delivery;

// The value of decisions_action_check and the three values of decisions_decision_check. No C# code branches on them.
internal static class DecisionNames
{
    public const string MergeAction = "merge";
    public const string MergedAsIs = "merged_as_is";
    public const string MergedAfterChanges = "merged_after_changes";
    public const string Closed = "closed";
}
