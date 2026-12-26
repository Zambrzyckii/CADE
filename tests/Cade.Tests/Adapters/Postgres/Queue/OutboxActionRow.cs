namespace Cade.Tests.Adapters.Postgres.Queue;

internal sealed class OutboxActionRow
{
    public int Seq { get; set; }

    public string Type { get; set; } = "";

    public string IdempotencyKey { get; set; } = "";

    public string? Workspace { get; set; }
}
