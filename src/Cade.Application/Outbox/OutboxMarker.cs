namespace Cade.Application.Outbox;

public static class OutboxMarker
{
    public const string Prefix = "<!-- cade";

    public static string ForKey(string key) => $"{Prefix} key={key} -->";

    // Leaves out every line that holds a marker. The text of an issue that CADE opened starts with one, and the handlers
    // refuse a text that holds one.
    public static string WithoutMarkers(string text) =>
        string.Join('\n', text.Split('\n').Where(line => !line.Contains(Prefix, StringComparison.Ordinal)));
}
