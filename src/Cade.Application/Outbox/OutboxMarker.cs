namespace Cade.Application.Outbox;

public static class OutboxMarker
{
    public const string Prefix = "<!-- cade";

    public static string ForKey(string key) => $"{Prefix} key={key} -->";
}
