namespace Cade.Tests.Architecture.Readability;

public sealed class ClientCommentRuleTests
{
    private const string ClientSource = "src/Cade.Panel/Client/src";

    /// <summary>Reads lines and not tokens, so two slashes inside a text of the client are an offender too.</summary>
    [Fact]
    public void A_plain_comment_is_one_line_that_stands_alone()
    {
        var files = SourceFiles.FilesOf(ClientSource, ".ts");

        var offenders = files
            .SelectMany(file => ForbiddenIn(File.ReadAllLines(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Client lines with a comment that is no JSDoc and no // alone on its line: [{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void No_doc_comment_has_more_than_three_lines_of_text()
    {
        var files = SourceFiles.FilesOf(ClientSource, ".ts");

        var offenders = files
            .SelectMany(file => DocComments.TooLongInTypeScript(File.ReadAllLines(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"JSDoc of the client with more than three lines of text: [{string.Join(", ", offenders)}].");
    }

    private static IEnumerable<int> ForbiddenIn(string[] lines) =>
        Enumerable.Range(0, lines.Length)
            .Where(at =>
                HoldsBlockComment(lines[at])
                || (lines[at].Contains("//", StringComparison.Ordinal) && !IsLineComment(lines[at]))
                || (IsLineComment(lines[at]) && (IsLineCommentAt(lines, at - 1) || IsLineCommentAt(lines, at + 1))))
            .Select(at => at + 1);

    private static bool HoldsBlockComment(string line) =>
        line.Replace("/**", string.Empty, StringComparison.Ordinal).Contains("/*", StringComparison.Ordinal);

    private static bool IsLineCommentAt(string[] lines, int at) =>
        at >= 0 && at < lines.Length && IsLineComment(lines[at]);

    private static bool IsLineComment(string line)
    {
        var text = line.TrimStart();
        return text.StartsWith("//", StringComparison.Ordinal) && !text.StartsWith("///", StringComparison.Ordinal);
    }
}
