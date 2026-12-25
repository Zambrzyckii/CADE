namespace Cade.Tests.Architecture.Readability;

public sealed class FolderRuleTests
{
    private const int MostFiles = 12;

    private static readonly string[] KindNames =
    [
        "Dtos",
        "Entities",
        "Models",
        "Rows",
        "Records",
        "Helpers",
        "Interfaces",
        "Names",
        "Types",
        "Common",
        "Utils",
        "Fakes",
        "Stubs",
        "Mocks",
        "Builders",
    ];

    [Fact]
    public void No_folder_holds_more_than_twelve_files()
    {
        var offenders = ReadableProjects.Finished
            .SelectMany(ReadableProjects.FoldersOf)
            .Select(folder => (Folder: folder, Files: ReadableProjects.FilesIn(folder, ".cs").Count))
            .Where(folder => folder.Files > MostFiles)
            .Select(folder => $"{folder.Folder} holds {folder.Files}")
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Folders with more than {MostFiles} .cs files, to be split by the parts of their feature: "
            + $"[{string.Join(", ", offenders)}].");
    }

    [Fact]
    public void No_folder_is_named_for_a_kind_of_type()
    {
        var offenders = ReadableProjects.Finished
            .SelectMany(ReadableProjects.FoldersOf)
            .Where(folder => KindNames.Contains(Path.GetFileName(folder)))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            $"Folders named for a kind of type and not for a feature: [{string.Join(", ", offenders)}].");
    }
}
