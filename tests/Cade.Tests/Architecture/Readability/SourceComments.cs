using System.Text;
using System.Text.RegularExpressions;

namespace Cade.Tests.Architecture.Readability;

/// <summary>
/// Knows of C# only text, character literals and comments, and does not follow the holes of an interpolated text.
/// A quote or a line break inside a hole can therefore hide a comment or invent one.
/// </summary>
internal static partial class SourceComments
{
    private const int LineCommentSlashes = 2;
    private const int DocCommentSlashes = 3;
    private const int FewestRawQuotes = 3;

    // Line numbers start at 1. A line of exactly three slashes is a doc comment and is not among them.
    public static IReadOnlyList<int> LinesIn(string code) =>
        [.. Comments(code).Select(comment => comment.Line).Distinct()];

    /// <summary>
    /// Line numbers start at 1. Allowed is a comment of two slashes that stands alone on its line.
    /// The line above and the line below it hold no comment of the same kind.
    /// </summary>
    public static IReadOnlyList<int> ForbiddenIn(string code)
    {
        var comments = Comments(code).ToList();
        var lines = comments.Select(comment => comment.Line).ToHashSet();

        return
        [
            .. comments
                .Where(comment =>
                    !IsLineComment(code, comment.At)
                    || !StandsAlone(code, comment.At)
                    || lines.Contains(comment.Line - 1)
                    || lines.Contains(comment.Line + 1))
                .Select(comment => comment.Line)
                .Distinct(),
        ];
    }

    // Every text and character literal becomes zeros and every comment becomes spaces, so the lines keep their numbers.
    public static string CodeOnly(string code)
    {
        var only = new StringBuilder(code.Length);
        var at = 0;
        while (at < code.Length)
        {
            var end = EndOfToken(code, at);
            only.Append(Masked(code, at, end));
            at = end;
        }

        return only.ToString();
    }

    private static IEnumerable<(int Line, int At)> Comments(string code)
    {
        var line = 1;
        var at = 0;
        while (at < code.Length)
        {
            if (IsCommentStart(code, at))
            {
                yield return (line, at);
            }

            var end = EndOfToken(code, at);
            line += code.AsSpan(at, end - at).Count('\n');
            at = end;
        }
    }

    private static string Masked(string code, int at, int end)
    {
        var token = code[at..end];
        if (IsAt(code, at, "/*") || IsAt(code, at, "//"))
        {
            return MaskText().Replace(token, " ");
        }

        return code[at] is '"' or '\'' ? MaskText().Replace(token, "0") : token;
    }

    private static bool IsLineComment(string code, int at) =>
        IsAt(code, at, "//") && RunOf(code, at, '/') == LineCommentSlashes;

    private static bool StandsAlone(string code, int at)
    {
        var lineStart = code.LastIndexOf('\n', Math.Max(at - 1, 0)) + 1;
        return code.AsSpan(lineStart, at - lineStart).IsWhiteSpace();
    }

    private static bool IsCommentStart(string code, int at) =>
        IsAt(code, at, "/*") || (IsAt(code, at, "//") && RunOf(code, at, '/') != DocCommentSlashes);

    private static bool IsAt(string code, int at, string text) =>
        string.CompareOrdinal(code, at, text, 0, text.Length) == 0;

    private static int RunOf(string code, int at, char character)
    {
        var end = at;
        while (end < code.Length && code[end] == character)
        {
            end++;
        }

        return end - at;
    }

    private static int EndOfToken(string code, int at) => code[at] switch
    {
        '"' => EndOfText(code, at),
        '\'' => EndOfEscapedText(code, at, '\''),
        '/' when IsAt(code, at, "/*") => EndAfter(code, at, "*/"),
        '/' when IsAt(code, at, "//") => EndBefore(code, at, '\n'),
        _ => at + 1,
    };

    private static int EndOfText(string code, int at)
    {
        if (IsVerbatim(code, at))
        {
            return EndOfVerbatimText(code, at);
        }

        var quotes = RunOf(code, at, '"');
        return quotes >= FewestRawQuotes ? EndOfRawText(code, at, quotes) : EndOfEscapedText(code, at, '"');
    }

    private static bool IsVerbatim(string code, int at) =>
        IsAt(code, Math.Max(at - 1, 0), "@\"") || IsAt(code, Math.Max(at - 2, 0), "@$\"");

    private static int EndOfVerbatimText(string code, int at)
    {
        var next = at + 1;
        while (next < code.Length)
        {
            var quotes = RunOf(code, next, '"');
            if (quotes % 2 == 1)
            {
                return next + quotes;
            }

            next += Math.Max(quotes, 1);
        }

        return code.Length;
    }

    private static int EndOfRawText(string code, int at, int opening)
    {
        var next = at + opening;
        while (next < code.Length)
        {
            var quotes = RunOf(code, next, '"');
            if (quotes >= opening)
            {
                return next + quotes;
            }

            next += Math.Max(quotes, 1);
        }

        return code.Length;
    }

    /// <summary>
    /// Ends before a line break, because a character literal and a text with escapes hold none outside a hole.
    /// A hole of an interpolated text may hold one, and such a text is cut there, because holes are not followed.
    /// </summary>
    private static int EndOfEscapedText(string code, int at, char closing)
    {
        var next = at + 1;
        while (next < code.Length)
        {
            if (code[next] == '\n')
            {
                return next;
            }

            if (code[next] == closing)
            {
                return next + 1;
            }

            next += code[next] == '\\' && !IsAt(code, next + 1, "\n") ? 2 : 1;
        }

        return code.Length;
    }

    private static int EndAfter(string code, int at, string closing)
    {
        var found = code.IndexOf(closing, at + closing.Length, StringComparison.Ordinal);
        return found < 0 ? code.Length : found + closing.Length;
    }

    private static int EndBefore(string code, int at, char closing)
    {
        var found = code.IndexOf(closing, at);
        return found < 0 ? code.Length : found;
    }

    [GeneratedRegex(@"[^\n]")]
    private static partial Regex MaskText();
}
