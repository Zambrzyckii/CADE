namespace Cade.Adapters.Postgres.Outbox;

internal sealed class TaskLockRow
{
    public int Attempt { get; set; }

    public string Status { get; set; } = "";
}
