namespace Cade.Adapters.Postgres.Panel.Tasks;

internal sealed class TaskSelectRow
{
    public long Id { get; set; }

    public string Slug { get; set; } = "";

    public string Repo { get; set; } = "";

    public string Title { get; set; } = "";

    public int? Issue { get; set; }

    public string Kind { get; set; } = "";

    public string Status { get; set; } = "";

    public string? StatusReason { get; set; }

    public string? MergeState { get; set; }

    public int Attempt { get; set; }

    public int? PullRequestNumber { get; set; }

    public DateTime StateSince { get; set; }

    public DateTime CreatedAt { get; set; }

    public bool HasLiveLease { get; set; }

    public bool HasOpenSplit { get; set; }

    public int Runs { get; set; }

    public decimal CostUsd { get; set; }

    public string? NewestRunId { get; set; }

    public string? NewestRunKind { get; set; }

    public string? NewestRunPassed { get; set; }

    public string? NewestRunDecision { get; set; }
}
