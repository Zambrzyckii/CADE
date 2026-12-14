using System.Globalization;
using System.Text;

namespace Cade.Application.Intake;

public static class CommentText
{
    public const int MaxBytes = 60_000;

    private const int MinimumFence = 3;
    private const int MaxFenceIndent = 3;
    private const int MaxListNumberDigits = 9;
    private const int MaxListSpaces = 4;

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
    // of the opening line, so a fence inside a list item stays inside it. A text that fits is returned unchanged. A cut
    // text ends with the marker and its line endings become line feeds. The result is empty when the marker does not
    // fit, so it is never longer than maxBytes.
    public static string CutClosingFences(string text, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var lines = SplitLines(text);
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
        if (indent > MaxFenceIndent || indent == line.Length)
        {
            return default;
        }

        return line[indent] is '`' or '~' ? FenceAt(line, indent, false) : ListItemFenceOf(line, indent);
    }

    // A fence can open on the line of a list marker, as in "- ```sh" or "1. ~~~". Its column is where the fence
    // starts, and it is tracked only up to the column of a fence that can stand on its own line.
    private static Fence ListItemFenceOf(string line, int indent)
    {
        var position = indent;
        if (line[position] is '-' or '+' or '*')
        {
            position++;
        }
        else
        {
            var digits = position;
            while (position < line.Length && char.IsAsciiDigit(line[position]))
            {
                position++;
            }

            if (position == digits || position - digits > MaxListNumberDigits || position == line.Length || line[position] is not ('.' or ')'))
            {
                return default;
            }

            position++;
        }

        var column = position;
        while (column < line.Length && line[column] == ' ')
        {
            column++;
        }

        return column - position is >= 1 and <= MaxListSpaces && column <= MaxFenceIndent && column < line.Length && line[column] is '`' or '~'
            ? FenceAt(line, column, true)
            : default;
    }

    private static Fence FenceAt(string line, int column, bool listItem)
    {
        var mark = line[column];
        var length = line.Skip(column).TakeWhile(c => c == mark).Count();
        return length >= MinimumFence ? new Fence(mark, length, column, listItem) : default;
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
            else if (!fence.ListItem && fence.Mark == open.Value.Mark && fence.Length >= open.Value.Length && info.Trim(' ', '\t').Length == 0)
            {
                open = null;
            }
        }

        return open;
    }

    private readonly record struct Fence(char Mark, int Length, int Indent, bool ListItem = false);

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
