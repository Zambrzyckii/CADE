namespace Cade.Adapters.Postgres.Delivery;

internal sealed class MergeDecisionCountsRow
{
    public int Total { get; set; }

    public int MergedAsIs { get; set; }
}
