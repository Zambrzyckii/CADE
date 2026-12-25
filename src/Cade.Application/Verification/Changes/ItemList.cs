using System.Globalization;

namespace Cade.Application.Verification.Changes;

internal static class ItemList
{
    public const int MaxShown = 5;

    /// <summary>
    /// Items are paths and names that an agent can choose, so '|' and line breaks must not reach a summary or a table cell.
    /// </summary>
    public static string Format(IReadOnlyList<string> items)
    {
        var shown = string.Join(", ", items.Take(MaxShown).Select(OneLine));
        return items.Count > MaxShown
            ? string.Create(CultureInfo.InvariantCulture, $"{shown} and {items.Count - MaxShown} more")
            : shown;
    }

    private static string OneLine(string item) =>
        item.Replace('|', '?').Replace('\r', '?').Replace('\n', '?');
}
