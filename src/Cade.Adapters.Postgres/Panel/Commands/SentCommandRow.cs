namespace Cade.Adapters.Postgres.Panel.Commands;

internal sealed class SentCommandRow
{
    public long TaskId { get; set; }

    public string IdempotencyKey { get; set; } = "";

    public string Status { get; set; } = "";

    public string Payload { get; set; } = "";

    public long? CommentId { get; set; }

    public string? LastError { get; set; }

    public DateTime UpdatedAt { get; set; }
}
