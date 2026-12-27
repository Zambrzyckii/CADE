namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class OpenedPullRequestSelectRow
{
    public long TaskId { get; set; }

    public int Number { get; set; }

    public DateTime OpenedAt { get; set; }

    public DateTime CreatedAt { get; set; }
}
