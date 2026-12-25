namespace Cade.Adapters.Postgres.Delivery;

internal static class DecisionNames
{
    public const string MergeAction = "merge";
    public const string ApproveSplitAction = "approve_split";
    public const string FileFindingAction = "file_finding";
    public const string SplitProposal = "split";
    public const string FileProposal = "file";
    public const string Approved = "approved";
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";
    public const string MergedAsIs = "merged_as_is";
    public const string MergedAfterChanges = "merged_after_changes";
    public const string Closed = "closed";
}
