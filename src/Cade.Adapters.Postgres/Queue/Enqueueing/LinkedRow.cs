namespace Cade.Adapters.Postgres.Queue.Enqueueing;

internal sealed class LinkedRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public string Kind { get; set; } = "";
}
