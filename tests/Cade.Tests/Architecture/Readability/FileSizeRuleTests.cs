namespace Cade.Tests.Architecture.Readability;

public sealed class FileSizeRuleTests
{
    private const int MostLines = 300;

    [Fact]
    public void No_source_file_is_longer_than_300_lines()
    {
        var offenders = ReadableProjects.Finished
            .Where(project => project.StartsWith("src/", StringComparison.Ordinal))
            .SelectMany(project => ReadableProjects.FilesOf(project, ".cs"))
            .Select(file => (File: file, Lines: File.ReadLines(ReadableProjects.FullPathOf(file)).Count()))
            .Where(file => file.Lines > MostLines)
            .Select(file => $"{file.File} has {file.Lines}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Files under src with more than {MostLines} lines, whose class must hand one responsibility to a type "
            + $"of its own: [{string.Join(", ", offenders)}].");
    }
}
