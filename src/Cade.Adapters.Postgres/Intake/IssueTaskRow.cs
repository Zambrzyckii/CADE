namespace Cade.Adapters.Postgres.Intake;

internal sealed class IssueTaskRow
{
    public long TaskId { get; set; }

    public string Slug { get; set; } = "";

    public long IssueRow { get; set; }

    public int Issue { get; set; }

    public string Status { get; set; } = "";

    public int Attempt { get; set; }

    public DateTime StateSince { get; set; }

    public string? StatusReason { get; set; }

    public int? PullRequestNumber { get; set; }

    public string? MergeState { get; set; }

    public int? ProposedSplit { get; set; }

    public bool ProposalPending { get; set; }
}
