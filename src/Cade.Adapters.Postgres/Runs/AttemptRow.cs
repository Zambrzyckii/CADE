namespace Cade.Adapters.Postgres.Runs;

internal sealed class AttemptRow
{
    public string Id { get; set; } = "";

    public string? Verification { get; set; }

    public string? Verdict { get; set; }

    public string? Question { get; set; }

    public string? Split { get; set; }

    public string? SplitProblems { get; set; }
}
