namespace Cade.Adapters.Postgres.Queue.Enqueueing;

internal sealed class StateRow
{
    public long Id { get; set; }

    public string Status { get; set; } = "";
}
