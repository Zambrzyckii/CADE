namespace Cade.Adapters.Postgres.Findings;

internal sealed class FindingRow
{
    public long Id { get; set; }

    public string Source { get; set; } = "";

    public string Text { get; set; } = "";

    public string? Path { get; set; }

    public string? Evidence { get; set; }

    public string? Category { get; set; }

    public DateTime CreatedAt { get; set; }

    public string Verdict { get; set; } = "";

    public string VerdictReason { get; set; } = "";
}
