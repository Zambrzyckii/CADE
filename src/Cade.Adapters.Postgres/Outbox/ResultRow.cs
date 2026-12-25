namespace Cade.Adapters.Postgres.Outbox;

internal sealed class ResultRow
{
    public string IdempotencyKey { get; set; } = "";

    public string? Result { get; set; }
}
