namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class DecidedPullRequestSelectRow
{
    public long Id { get; set; }

    public int Number { get; set; }

    public string Decision { get; set; } = "";

    public DateTime DecidedAt { get; set; }
}
