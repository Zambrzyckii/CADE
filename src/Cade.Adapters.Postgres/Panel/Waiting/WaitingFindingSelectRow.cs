namespace Cade.Adapters.Postgres.Panel.Waiting;

internal sealed class WaitingFindingSelectRow
{
    public long Id { get; set; }

    public DateTime? ProposedAt { get; set; }

    public string Repo { get; set; } = "";

    public string Text { get; set; } = "";

    public string? Path { get; set; }

    public string? Evidence { get; set; }

    public string? Category { get; set; }

    public string? VerdictReason { get; set; }

    public int? Issue { get; set; }
}
