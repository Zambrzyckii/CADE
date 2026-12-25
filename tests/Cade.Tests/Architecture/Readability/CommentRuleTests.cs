namespace Cade.Tests.Architecture.Readability;

public sealed class CommentRuleTests
{
    [Fact]
    public void No_file_of_a_finished_project_holds_a_comment()
    {
        var offenders = ReadableProjects.Finished
            .SelectMany(project => ReadableProjects.FilesOf(project, ".cs"))
            .SelectMany(file => SourceComments.LinesIn(File.ReadAllText(ReadableProjects.FullPathOf(file)))
                .Select(line => $"{file}:{line}"))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Comments that are no doc comment, which the conventions forbid: [{string.Join(", ", offenders)}].");
    }
}
