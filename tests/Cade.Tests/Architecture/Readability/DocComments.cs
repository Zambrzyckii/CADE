namespace Cade.Tests.Architecture.Readability;

// Reads lines and not tokens, so a line of a text that starts like a doc comment counts as one.
internal static class DocComments
{
    private const int FewestLinesOfText = 2;
    private const int MostLinesOfText = 3;
    private const string CSharpStart = "///";
    private const string JsDocStart = "/**";
    private const string BlockCommentStart = "/*";
    private const string JsDocEnd = "*/";

    private static readonly string[] SummaryTags = ["<summary>", "</summary>"];

    // Line numbers start at 1.
    public static IReadOnlyList<int> WrongSizeInCSharp(IReadOnlyList<string> lines) =>
        [.. CSharpComments(lines).Where(comment => !HasAllowedSize(comment.Text)).Select(comment => comment.Line)];

    // Line numbers start at 1.
    public static IReadOnlyList<int> WrongSizeInTypeScript(IReadOnlyList<string> lines) =>
        [.. JsDocComments(lines).Where(comment => !HasAllowedSize(comment.Text)).Select(comment => comment.Line)];

    private static bool HasAllowedSize(int linesOfText) => linesOfText is >= FewestLinesOfText and <= MostLinesOfText;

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
            var rest = opening[BlockCommentStart.Length..];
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
