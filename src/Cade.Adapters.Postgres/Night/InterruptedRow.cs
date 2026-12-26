namespace Cade.Adapters.Postgres.Night;

internal sealed class InterruptedRow
{
    public string Repo { get; set; } = "";

    public DateOnly Night { get; set; }
}
