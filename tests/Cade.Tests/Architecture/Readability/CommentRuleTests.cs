namespace Cade.Tests.Architecture.Readability;

public sealed class CommentRuleTests
{
    [Fact]
    public void A_plain_comment_is_one_line_that_stands_alone()
    {
        var offenders = SourceFiles.Projects
            .SelectMany(project => SourceFiles.FilesOf(project, ".cs"))
            .SelectMany(file => SourceComments.ForbiddenIn(File.ReadAllText(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Comments that are no doc comment and no line comment alone on its line: [{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void No_doc_comment_has_more_than_three_lines_of_text()
    {
        var offenders = SourceFiles.Projects
            .SelectMany(project => SourceFiles.FilesOf(project, ".cs"))
            .SelectMany(file => DocComments.TooLongInCSharp(File.ReadAllLines(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Doc comments with more than three lines of text, which the conventions forbid: [{string.Join(", ", offenders)}].");
    }
}
