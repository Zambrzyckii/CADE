namespace Cade.Adapters.Postgres.Delivery.Epics;

internal sealed class ChildRow
{
    public long ParentId { get; set; }

    public string Slug { get; set; } = "";

    public int Issue { get; set; }

    public string Status { get; set; } = "";

    public string? MergeState { get; set; }
}
