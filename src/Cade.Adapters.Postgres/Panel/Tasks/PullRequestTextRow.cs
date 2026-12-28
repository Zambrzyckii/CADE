namespace Cade.Adapters.Postgres.Panel.Tasks;

internal sealed class PullRequestTextRow
{
    public string IdempotencyKey { get; set; } = "";

    public string Payload { get; set; } = "";
}
