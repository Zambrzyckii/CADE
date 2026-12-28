namespace Cade.Adapters.Postgres.Outbox.Claiming;

internal sealed class ActionRow
{
    public long Id { get; set; }

    public long? TaskId { get; set; }

    public int? Attempt { get; set; }

    public long? IssueId { get; set; }

    public long? FindingId { get; set; }

    public string? ItemRepo { get; set; }

    public int? ItemNumber { get; set; }

    public double WaitedSeconds { get; set; }

    public int Seq { get; set; }

    public string Type { get; set; } = "";

    public string IdempotencyKey { get; set; } = "";

    public string Payload { get; set; } = "";

    public int Attempts { get; set; }

    public int MaxAttempts { get; set; }

    public string? TraceParent { get; set; }
}
