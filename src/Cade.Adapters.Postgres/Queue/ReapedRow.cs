namespace Cade.Adapters.Postgres.Queue;

internal sealed class ReapedRow
{
    public long Id { get; set; }

    public string Status { get; set; } = "";
}
