namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class OwnerWaitSelectRow
{
    public long CommentId { get; set; }

    public string RunId { get; set; } = "";

    public string? AskedAt { get; set; }

    public DateTime CommentedAt { get; set; }
}
