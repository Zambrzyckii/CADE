namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class DecisionWaitSelectRow
{
    public long Id { get; set; }

    public DateTime ProposedAt { get; set; }

    public DateTime DecidedAt { get; set; }
}
