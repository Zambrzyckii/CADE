using System.Globalization;
using System.Text;

namespace Cade.Application.Intake;

public static class CommentText
{
    public const int MaxBytes = 60_000;

    private const int MinimumFence = 3;

    public static string Fenced(string text, string info = "text")
    {
        var fence = new string('`', Math.Max(MinimumFence, LongestBacktickRun(text) + 1));
        return $"{fence}{info}\n{text}\n{fence}";
    }

    // A code span whose backtick run is longer than any run inside the text, so the text cannot close it. A text that
    // starts or ends with a backtick gets one space inside the span on both sides, as CommonMark asks.
    public static string InlineCode(string text)
    {
        var fence = new string('`', LongestBacktickRun(text) + 1);
        var padding = text.StartsWith('`') || text.EndsWith('`') ? " " : "";
        return $"{fence}{padding}{text}{padding}{fence}";
    }

    public static string Cut(string text, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var marker = $"[cut at {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes]";
        var budget = maxBytes - Encoding.UTF8.GetByteCount(marker) - 1;
        // The budget holds back one byte for the line break before the marker. When no line fits, the marker stands alone
        // without that break, so at -1 the marker alone still fits, and only below -1 does it overflow maxBytes.
        if (budget < -1)
        {
            return "";
        }

        var kept = new List<string>();
        var size = 0;
        foreach (var line in text.Split('\n'))
        {
            size += Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
            if (size > budget)
            {
                break;
            }

            kept.Add(line);
        }

        kept.Add(marker);
        return string.Join('\n', kept);
    }

    private static int LongestBacktickRun(string text)
    {
        int longest = 0, run = 0;
        foreach (var c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        return longest;
    }
}
