namespace Cade.Application.Outbox;

public static class OutboxMarker
{
    public const string Prefix = "<!-- cade";

    public static string ForKey(string key) => $"{Prefix} key={key} -->";

    public static string WithoutMarkers(string text) =>
        string.Join('\n', text.Split('\n').Where(line => !line.Contains(Prefix, StringComparison.Ordinal)));
}
