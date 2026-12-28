namespace Cade.Adapters.Postgres.Panel.Items;

internal sealed class SentItemActionRow
{
    public string ItemRepo { get; set; } = "";

    public int ItemNumber { get; set; }

    public string IdempotencyKey { get; set; } = "";

    public string Type { get; set; } = "";

    public string Status { get; set; } = "";

    public long? CommentId { get; set; }

    public string? LastError { get; set; }

    public DateTime UpdatedAt { get; set; }
}
