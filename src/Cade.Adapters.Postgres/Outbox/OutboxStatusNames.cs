namespace Cade.Adapters.Postgres.Outbox;

// The four values of outbox_actions_status_check. No C# code branches on an outbox status, so there is no enum.
internal static class OutboxStatusNames
{
    public const string Pending = "pending";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
}
