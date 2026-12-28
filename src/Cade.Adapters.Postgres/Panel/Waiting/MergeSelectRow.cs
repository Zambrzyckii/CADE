namespace Cade.Adapters.Postgres.Panel.Waiting;

internal sealed class MergeSelectRow
{
    public long TaskId { get; set; }

    public string Category { get; set; } = "";

    public string? Proposal { get; set; }

    public DateTime? ProposedAt { get; set; }

    public string? ProposalRunId { get; set; }

    public string? Verdict { get; set; }

    public string? ReviewedSha { get; set; }
}
