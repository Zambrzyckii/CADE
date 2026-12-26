namespace Cade.Adapters.Postgres.Panel.Nights;

internal sealed class NightFindingSelectRow
{
    public long Id { get; set; }

    public long JobId { get; set; }

    public string Text { get; set; } = "";

    public string? Path { get; set; }

    public string? Category { get; set; }

    public string? Verdict { get; set; }

    public string? VerdictReason { get; set; }

    public int? Issue { get; set; }

    public int? DuplicateOfIssue { get; set; }
}
