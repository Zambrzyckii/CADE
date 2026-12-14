using System.Globalization;
using System.Text;

namespace Cade.Application.Intake;

public static class CommentText
{
    public const int MaxBytes = 60_000;

    private const int MinimumFence = 3;
    private const int MaxFenceIndent = 3;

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

    // Cut keeps whole lines and does not look at fences, so a fence opened in the kept text could swallow what the caller
    // writes next. This variant closes such a fence with a fence of the same character and length before the marker.
    // A cut text always ends with the marker, also when no line fits.
    public static string CutClosingFences(string text, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var marker = $"[cut at {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes]";
        var lines = text.Split('\n');
        var budget = maxBytes - Encoding.UTF8.GetByteCount(marker) - 1 - (LongestFenceRun(lines) + 1);
        var kept = new List<string>();
        var size = 0;
        foreach (var line in lines)
        {
            size += Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
            if (size > budget)
            {
                break;
            }

            kept.Add(line);
        }

        if (OpenFence(kept) is var (mark, length))
        {
            kept.Add(new string(mark, length));
        }

        kept.Add(marker);
        return string.Join('\n', kept);
    }

    private static int LongestFenceRun(IEnumerable<string> lines) =>
        lines.Select(FenceRun).Select(fence => fence.Length).DefaultIfEmpty(0).Max();

    private static (char Mark, int Length) FenceRun(string line)
    {
        var rest = line.TrimEnd('\r');
        var indent = rest.Length - rest.TrimStart(' ').Length;
        if (indent > MaxFenceIndent || indent == rest.Length || rest[indent] is not ('`' or '~'))
        {
            return default;
        }

        var mark = rest[indent];
        var length = rest.Skip(indent).TakeWhile(c => c == mark).Count();
        return length >= MinimumFence ? (mark, length) : default;
    }

    private static (char Mark, int Length)? OpenFence(IEnumerable<string> lines)
    {
        (char Mark, int Length)? open = null;
        foreach (var line in lines)
        {
            var (mark, length) = FenceRun(line);
            if (length == 0)
            {
                continue;
            }

            var info = line.TrimEnd('\r').TrimStart(' ')[length..];
            if (open is null)
            {
                open = mark == '`' && info.Contains('`') ? null : (mark, length);
            }
            else if (mark == open.Value.Mark && length >= open.Value.Length && info.Trim().Length == 0)
            {
                open = null;
            }
        }

        return open;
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
