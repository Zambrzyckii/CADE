using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cade.Application.Intake;

public static partial class CommentText
{
    public const int MaxBytes = 60_000;

    private const int MinimumFence = 3;

    /// <summary>An unclosed fence matches to the end of the text, because GitHub reads it that way.</summary>
    private const string FencedBlock =
        @"^[ \t]*(?<fence>(?>`{3,}(?=[^`\n]*$)|~{3,}))(?s:.*?)(^[ \t]*\k<fence>[`~]*[ \t\r]*$|\z)";
    private const string CodeSpan = @"(?<!`)(?<run>(?>`+))[^\n]*?(?<!`)\k<run>(?!`)";
    private const string Mention = "(?<![A-Za-z0-9])@[A-Za-z0-9][A-Za-z0-9/_-]*";

    public static string Fenced(string text, string info = "text")
    {
        var fence = new string('`', Math.Max(MinimumFence, LongestBacktickRun(text) + 1));
        return $"{fence}{info}\n{text}\n{fence}";
    }

    /// <summary>
    /// The backtick run of the span is longer than any run in the text, so the text cannot close it.
    /// A text that starts or ends with a backtick gets a space on both sides, as CommonMark asks.
    /// </summary>
    public static string InlineCode(string text)
    {
        var fence = new string('`', LongestBacktickRun(text) + 1);
        var padding = text.StartsWith('`') || text.EndsWith('`') ? " " : "";
        return $"{fence}{padding}{text}{padding}{fence}";
    }

    /// <summary>
    /// The result has no HTML comment, tag or notifying mention, and no bracket that opens a link, image, definition or footnote.
    /// A bracket matters because GitHub hides a reference definition and fetches an image.
    /// The opening of an HTML comment is escaped inside code too, because GitHub may see code where the pattern sees none.
    /// The rest is best effort, so a text crafted to make GitHub see code elsewhere can still get a mention or an image through.
    /// Invisible characters, the words after the language of a fence and surplus table cells stay as they are.
    /// </summary>
    public static string Inert(string text) =>
        CodeMentionTagOrBracket().Replace(
            text.Replace("<!--", "&lt;!--", StringComparison.Ordinal),
            match => match.Value[0] switch
            {
                '@' => InlineCode(match.Value),
                '<' => "&lt;",
                '[' => "&#91;",
                _ => match.Value,
            });

    /// <summary>The check allows a budget of -1, because a marker that stands alone needs no byte for the line break.</summary>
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

    /// <summary>The atomic groups keep a backtick run whole, so a long run is not tried again at every shorter length.</summary>
    [GeneratedRegex(
        $"{FencedBlock}|{CodeSpan}|{Mention}|[<\\[]",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Multiline)]
    private static partial Regex CodeMentionTagOrBracket();
}
