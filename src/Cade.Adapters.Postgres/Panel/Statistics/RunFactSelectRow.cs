namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class RunFactSelectRow
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public DateTime StartedAt { get; set; }

    public long DurationMs { get; set; }

    public string Outcome { get; set; } = "";

    public decimal? TotalCostUsd { get; set; }

    public bool? ChecksPassed { get; set; }

    public string? VerifiedAt { get; set; }
}
