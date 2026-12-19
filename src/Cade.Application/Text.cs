using System.Globalization;
using System.Text;

namespace Cade.Application;

internal static class Text
{
    public static string OneLine(string text) => new([.. text.Select(character => char.IsControl(character) ? ' ' : character)]);

    public static string FirstLine(string text, int maxChars)
    {
        var line = text.Split('\n', 2)[0].TrimEnd('\r');
        if (line.Length <= maxChars)
        {
            return line;
        }

        return line[..(char.IsHighSurrogate(line[maxChars - 1]) ? maxChars - 1 : maxChars)];
    }

    // There is no marker parameter, so a cut text can name only the budget it was cut to.
    public static string Shorten(string text, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var marker = $" [cut at {maxBytes.ToString(CultureInfo.InvariantCulture)} bytes]";
        var kept = new StringBuilder();
        var size = Encoding.UTF8.GetByteCount(marker);
        foreach (var rune in text.EnumerateRunes())
        {
            size += rune.Utf8SequenceLength;
            if (size > maxBytes)
            {
                break;
            }

            kept.Append(rune.ToString());
        }

        return kept + marker;
    }

    // The marker line goes past maxBytes, unlike CommentText.Cut, which reserves its room inside the budget.
    public static (string Text, bool Cut) WholeLines(IEnumerable<string> lines, int maxBytes, string marker)
    {
        var cut = false;
        var kept = new List<string>();
        var used = 0;
        foreach (var line in lines)
        {
            var size = Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
            if (used + size > maxBytes)
            {
                kept.Add(marker);
                cut = true;
                break;
            }

            used += size;
            kept.Add(line);
        }

        return (string.Join('\n', kept), cut);
    }
}
