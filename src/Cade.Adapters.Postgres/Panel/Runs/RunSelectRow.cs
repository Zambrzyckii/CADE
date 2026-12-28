namespace Cade.Adapters.Postgres.Panel.Runs;

internal sealed class RunSelectRow
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public long? TaskId { get; set; }

    public long? JobId { get; set; }

    public int? Attempt { get; set; }

    public string Model { get; set; } = "";

    public DateTime StartedAt { get; set; }

    public long DurationMs { get; set; }

    public string Outcome { get; set; } = "";

    public string? Error { get; set; }

    public decimal? TotalCostUsd { get; set; }

    public int? NumTurns { get; set; }

    public int ToolCalls { get; set; }

    public string RecordPath { get; set; } = "";

    public string? Slug { get; set; }

    public string? Title { get; set; }

    public int? Issue { get; set; }

    public string? Repo { get; set; }

    public string? Verification { get; set; }

    public string? VerifiedAt { get; set; }

    public string? Verdict { get; set; }

    public string? Question { get; set; }

    public string? AskedAt { get; set; }

    public bool HasSplit { get; set; }

    public string? Document { get; set; }
}
