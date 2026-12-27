namespace Cade.Adapters.Postgres.Queue;

internal sealed class StopRow
{
    public string Current { get; set; } = "";

    public string? Was { get; set; }
}
