namespace Cade.Application.Outbox;

public static class OutboxMarker
{
    public const string Prefix = "<!-- cade";

    public static string ForKey(string key) => $"{Prefix} key={key} -->";

    /// <summary>
    /// The text of an issue that CADE opened starts with a marker, and the handlers refuse a text that holds one.
    /// </summary>
    public static string WithoutMarkers(string text) =>
        string.Join('\n', text.Split('\n').Where(line => !line.Contains(Prefix, StringComparison.Ordinal)));
}
