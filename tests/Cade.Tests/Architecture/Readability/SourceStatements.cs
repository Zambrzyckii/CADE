using System.Text.RegularExpressions;

namespace Cade.Tests.Architecture.Readability;

/// <summary>
/// Follows only brackets in the code that <see cref="SourceComments.CodeOnly"/> leaves, and knows nothing else of C#.
/// So it tells an argument list and the block of a switch expression, and sees nothing inside the hole of a text.
/// </summary>
internal static partial class SourceStatements
{
    private const char ArgumentList = '(';
    private const char Block = '{';
    private const char SwitchBlock = 's';
    private const char Nothing = ' ';

    // Line numbers start at 1.
    public static IReadOnlyList<int> LambdasThatStartAnArgumentLine(string code)
    {
        var lambdas = Lines(code).Where(line => line.OpenAtStart == ArgumentList && LambdaStart().IsMatch(line.Text));

        return [.. lambdas.Select(line => line.Number)];
    }

    // Line numbers start at 1.
    public static IReadOnlyList<int> ConditionsOverLines(string code)
    {
        var broken = Lines(code).Where(line => StartsOrEndsWith(line.Text, "||") || StartsOrEndsWith(line.Text, "&&"));

        return [.. broken.Select(line => line.Number)];
    }

    /// <summary>
    /// Line numbers start at 1. A line that starts with when is the filter of a catch if the line above starts with catch.
    /// Such a filter is no part of a pattern and is left alone.
    /// </summary>
    public static IReadOnlyList<int> ArmsOverLines(string code)
    {
        var broken = new List<int>();
        var above = "";
        foreach (var line in Lines(code))
        {
            var endsWithArrow = line.OpenAtEnd == SwitchBlock && line.Text.EndsWith("=>", StringComparison.Ordinal);
            var continuesPattern = StartsWithWord(line.Text, "or") || StartsWithWord(line.Text, "and");
            var startsGuard = StartsWithWord(line.Text, "when") && !StartsWithWord(above, "catch");
            if (endsWithArrow || continuesPattern || startsGuard)
            {
                broken.Add(line.Number);
            }

            above = line.Text;
        }

        return broken;
    }

    private static IEnumerable<(int Number, string Text, char OpenAtStart, char OpenAtEnd)> Lines(string code)
    {
        var open = new Stack<char>();
        var above = "";
        var number = 0;
        foreach (var line in SourceComments.CodeOnly(code).Split('\n'))
        {
            number++;
            var openAtStart = Innermost(open);
            for (var at = 0; at < line.Length; at++)
            {
                Follow(open, line, at, above);
            }

            var text = line.Trim();
            if (text.Length == 0)
            {
                continue;
            }

            above = text;
            yield return (number, text, openAtStart, Innermost(open));
        }
    }

    private static char Innermost(Stack<char> open) => open.Count > 0 ? open.Peek() : Nothing;

    private static void Follow(Stack<char> open, string line, int at, string above)
    {
        switch (line[at])
        {
            case '(' or '[':
                open.Push(line[at]);
                break;
            case '{':
                open.Push(OpensSwitch(line, at, above) ? SwitchBlock : Block);
                break;
            case ')' or ']' or '}' when open.Count > 0:
                open.Pop();
                break;
        }
    }

    private static bool OpensSwitch(string line, int at, string above)
    {
        var onLine = line[..at].Trim();
        var before = onLine.Length > 0 ? onLine : above;

        return EndsWithWord(before, "switch");
    }

    private static bool StartsOrEndsWith(string text, string sign) =>
        text.StartsWith(sign, StringComparison.Ordinal) || text.EndsWith(sign, StringComparison.Ordinal);

    private static bool StartsWithWord(string text, string word)
    {
        var endsThere = text.Length == word.Length || !IsWordCharacter(text[Math.Min(word.Length, text.Length - 1)]);

        return text.StartsWith(word, StringComparison.Ordinal) && endsThere;
    }

    private static bool EndsWithWord(string text, string word)
    {
        var startsThere = text.Length == word.Length || !IsWordCharacter(text[Math.Max(text.Length - word.Length - 1, 0)]);

        return text.EndsWith(word, StringComparison.Ordinal) && startsThere;
    }

    private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

    [GeneratedRegex(@"^((async|static)\s+)*(\([^()]*\)|[A-Za-z_]\w*)\s*=>")]
    private static partial Regex LambdaStart();
}
