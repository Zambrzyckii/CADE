namespace Cade.Tests.Architecture.Readability;

public sealed class CommentRuleTests
{
    [Fact]
    public void No_file_of_a_finished_project_holds_a_comment()
    {
        var offenders = ReadableProjects.Finished
            .SelectMany(project => SourceFiles.FilesOf(project, ".cs"))
            .SelectMany(file => SourceComments.LinesIn(File.ReadAllText(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Comments that are no doc comment, which the conventions forbid: [{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void No_doc_comment_has_more_than_three_lines_of_text()
    {
        var offenders = ReadableProjects.Finished
            .SelectMany(project => SourceFiles.FilesOf(project, ".cs"))
            .SelectMany(file => DocComments.TooLongInCSharp(File.ReadAllLines(SourceFiles.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Doc comments with more than three lines of text, which the conventions forbid: [{string.Join(", ", offenders)}].");
    }
}
