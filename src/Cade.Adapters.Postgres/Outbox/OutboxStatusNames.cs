namespace Cade.Adapters.Postgres.Outbox;

internal static class OutboxStatusNames
{
    public const string Pending = "pending";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
}
