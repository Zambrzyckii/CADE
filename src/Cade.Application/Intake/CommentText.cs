using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Cade.Application.Intake;

public static partial class CommentText
{
    public const int MaxBytes = 60_000;

    private const int MinimumFence = 3;

    // A fence that is never closed runs to the end of the text, as on GitHub.
    private const string FencedBlock =
        @"^[ \t]*(?<fence>(?>`{3,}(?=[^`\n]*$)|~{3,}))(?s:.*?)(^[ \t]*\k<fence>[`~]*[ \t\r]*$|\z)";
    private const string CodeSpan = @"(?<!`)(?<run>(?>`+))[^\n]*?(?<!`)\k<run>(?!`)";
    private const string Mention = "(?<![A-Za-z0-9])@[A-Za-z0-9][A-Za-z0-9/_-]*";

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

    // Markdown of an agent without an HTML comment, a tag, a mention that notifies somebody or a bracket that opens a link, an
    // image, a reference definition or a footnote. GitHub hides a definition and fetches an image. The opening of a comment is
    // escaped everywhere, also in code, because GitHub may see code where the pattern does not and the other way round.
    // The rest is best effort. A text crafted so that GitHub sees code elsewhere can still get a mention, an image or a
    // definition through. Invisible characters, the words after the language of a fence and surplus table cells stay hidden.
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

    // The atomic groups keep a run of backticks whole, so a long run is not tried again at every shorter length.
    [GeneratedRegex(
        $"{FencedBlock}|{CodeSpan}|{Mention}|[<\\[]",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Multiline)]
    private static partial Regex CodeMentionTagOrBracket();
}
