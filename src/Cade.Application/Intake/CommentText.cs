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
    // writes next. This variant closes such a fence on a line of its own, with the character, the length and the indent
    // of the opening line, so a fence inside a list item stays inside it. It does so whether or not the text is cut.
    // A cut text ends with the marker and its line endings become line feeds. The result is empty when the marker does
    // not fit, so it is never longer than maxBytes.
    public static string CutClosingFences(string text, int maxBytes)
    {
        var lines = SplitLines(text);
        var closer = OpenFence(lines) is { } open ? "\n" + Closing(open) : "";
        if (Encoding.UTF8.GetByteCount(text) + Encoding.UTF8.GetByteCount(closer) <= maxBytes)
        {
            return text + closer;
        }

        var marker = $"[cut at {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes]";
        var budget = maxBytes - Encoding.UTF8.GetByteCount(marker) - 1 - (LongestClosing(lines) + 1);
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

        if (OpenFence(kept) is { } stillOpen)
        {
            kept.Add(Closing(stillOpen));
        }

        kept.Add(marker);
        var result = string.Join('\n', kept);
        return Encoding.UTF8.GetByteCount(result) <= maxBytes ? result : "";
    }

    private static string Closing(Fence fence) => new string(' ', fence.Indent) + new string(fence.Mark, fence.Length);

    private static int LongestClosing(IEnumerable<string> lines) =>
        lines.Select(FenceOf).Select(fence => fence.Indent + fence.Length).DefaultIfEmpty(0).Max();

    private static Fence FenceOf(string line)
    {
        var indent = line.Length - line.TrimStart(' ').Length;
        if (indent > MaxFenceIndent || indent == line.Length || line[indent] is not ('`' or '~'))
        {
            return default;
        }

        var mark = line[indent];
        var length = line.Skip(indent).TakeWhile(c => c == mark).Count();
        return length >= MinimumFence ? new Fence(mark, length, indent) : default;
    }

    private static Fence? OpenFence(IEnumerable<string> lines)
    {
        Fence? open = null;
        foreach (var line in lines)
        {
            var fence = FenceOf(line);
            if (fence.Length == 0)
            {
                continue;
            }

            var info = line[(fence.Indent + fence.Length)..];
            if (open is null)
            {
                open = fence.Mark == '`' && info.Contains('`') ? null : fence;
            }
            else if (fence.Mark == open.Value.Mark && fence.Length >= open.Value.Length && info.Trim(' ', '\t').Length == 0)
            {
                open = null;
            }
        }

        return open;
    }

    private readonly record struct Fence(char Mark, int Length, int Indent);

    private static string[] SplitLines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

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
