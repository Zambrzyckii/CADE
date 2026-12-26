namespace Cade.Adapters.Postgres.Delivery.Epics;

internal sealed class EpicRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public string Repo { get; set; } = "";

    public int Attempt { get; set; }

    public int Issue { get; set; }

    public string? ProposalRunId { get; set; }

    public string? Payload { get; set; }
}
