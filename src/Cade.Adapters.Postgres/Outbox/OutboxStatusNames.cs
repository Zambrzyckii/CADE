namespace Cade.Adapters.Postgres.Outbox;

/// <summary>
/// The four values that outbox_actions_status_check allows.
/// No C# code branches on an outbox status, so there is no enum.
/// </summary>
internal static class OutboxStatusNames
{
    public const string Pending = "pending";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
}
