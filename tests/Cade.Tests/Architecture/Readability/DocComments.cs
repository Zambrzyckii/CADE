namespace Cade.Tests.Architecture.Readability;

/// <summary>Reads lines and not tokens, so a line of a text that starts like a doc comment counts as one.</summary>
internal static class DocComments
{
    private const int MostLinesOfText = 3;
    private const string CSharpStart = "///";
    private const string JsDocStart = "/**";
    private const string JsDocOpening = "/*";
    private const string JsDocEnd = "*/";

    private static readonly string[] SummaryTags = ["<summary>", "</summary>"];

    /// <summary>Each number is the first line of a doc comment that is too long. Line numbers start at 1.</summary>
    public static IReadOnlyList<int> TooLongInCSharp(IReadOnlyList<string> lines) =>
        [.. CSharpComments(lines).Where(comment => comment.Text > MostLinesOfText).Select(comment => comment.Line)];

    /// <summary>Each number is the first line of a JSDoc that is too long. Line numbers start at 1.</summary>
    public static IReadOnlyList<int> TooLongInTypeScript(IReadOnlyList<string> lines) =>
        [.. JsDocComments(lines).Where(comment => comment.Text > MostLinesOfText).Select(comment => comment.Line)];

    private static IEnumerable<(int Line, int Text)> CSharpComments(IReadOnlyList<string> lines)
    {
        var at = 0;
        while (at < lines.Count)
        {
            var end = at;
            while (end < lines.Count && IsCSharpDocLine(lines[end]))
            {
                end++;
            }

            if (end > at)
            {
                yield return (at + 1, lines.Skip(at).Take(end - at).Count(HoldsCSharpText));
            }

            at = Math.Max(end, at + 1);
        }
    }

    private static bool IsCSharpDocLine(string line) =>
        line.TrimStart().StartsWith(CSharpStart, StringComparison.Ordinal);

    private static bool HoldsCSharpText(string line) =>
        SummaryTags.Aggregate(line.TrimStart()[CSharpStart.Length..], WithoutTag).Trim().Length > 0;

    private static string WithoutTag(string text, string tag) => text.Replace(tag, string.Empty, StringComparison.Ordinal);

    private static IEnumerable<(int Line, int Text)> JsDocComments(IReadOnlyList<string> lines)
    {
        var at = 0;
        while (at < lines.Count)
        {
            var opening = lines[at].TrimStart();
            if (!opening.StartsWith(JsDocStart, StringComparison.Ordinal))
            {
                at++;
                continue;
            }

            var first = at;
            var text = 0;
            var rest = opening[JsDocOpening.Length..];
            while (!rest.Contains(JsDocEnd, StringComparison.Ordinal) && at < lines.Count - 1)
            {
                text += HoldsJsDocText(rest) ? 1 : 0;
                at++;
                rest = lines[at];
            }

            text += HoldsJsDocText(rest.Split(JsDocEnd)[0]) ? 1 : 0;
            yield return (first + 1, text);
            at++;
        }
    }

    private static bool HoldsJsDocText(string line) => line.Trim().TrimStart('*').Trim().Length > 0;
}
