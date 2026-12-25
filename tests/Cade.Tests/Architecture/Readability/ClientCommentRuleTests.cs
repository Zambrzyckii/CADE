namespace Cade.Tests.Architecture.Readability;

public sealed class ClientCommentRuleTests
{
    private const string Panel = "src/Cade.Panel";
    private const string ClientSource = "src/Cade.Panel/Client/src";

    /// <summary>Reads lines and not tokens, so two slashes inside a text of the client are an offender too.</summary>
    [Fact]
    public void No_file_of_the_client_holds_a_comment()
    {
        var files = ReadableProjects.Finished.Contains(Panel) ? SourceFiles.FilesOf(ClientSource, ".ts") : [];

        var offenders = files
            .SelectMany(file => File.ReadLines(SourceFiles.FullPathOf(file))
                .Select((text, index) => (Text: text, Place: $"{file}:{index + 1}")))
            .Where(line => HoldsComment(line.Text))
            .Select(line => line.Place)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Lines of the client that hold // or a block comment that is no JSDoc: [{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void No_doc_comment_has_more_than_three_lines_of_text()
    {
        var files = ReadableProjects.Finished.Contains(Panel) ? SourceFiles.FilesOf(ClientSource, ".ts") : [];

        var offenders = files
            .SelectMany(file => DocComments.TooLongInTypeScript(File.ReadAllLines(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"JSDoc of the client with more than three lines of text: [{string.Join(", ", offenders)}].");
    }

    private static bool HoldsComment(string line) =>
        line.Contains("//", StringComparison.Ordinal)
        || line.Replace("/**", string.Empty, StringComparison.Ordinal).Contains("/*", StringComparison.Ordinal);
}
