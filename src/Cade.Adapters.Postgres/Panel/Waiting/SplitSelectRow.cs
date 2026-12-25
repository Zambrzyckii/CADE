namespace Cade.Adapters.Postgres.Panel.Waiting;

internal sealed class SplitSelectRow
{
    public long TaskId { get; set; }

    public string? ProposalRunId { get; set; }

    public string? Payload { get; set; }
}
