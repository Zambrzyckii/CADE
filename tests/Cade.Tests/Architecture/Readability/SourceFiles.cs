namespace Cade.Tests.Architecture.Readability;

internal static class SourceFiles
{
    public const string EndToEndTests = "tests/Cade.EndToEnd";

    private static readonly string[] NeverRead = ["bin", "obj", "node_modules", "dist", ".angular", "Migrations"];

    public static IReadOnlyList<string> Projects { get; } =
        [.. ProjectRules.All.Select(rule => $"src/{rule.Project}"), "tests/Cade.Tests", EndToEndTests];

    // Every path is relative to the root and has forward slashes.
    public static IReadOnlyList<string> FoldersOf(string folder)
    {
        var below = Directory.GetDirectories(FullPathOf(folder))
            .Select(path => Path.GetFileName(path))
            .Where(name => !NeverRead.Contains(name))
            .Order(StringComparer.Ordinal)
            .SelectMany(name => FoldersOf($"{folder}/{name}"));
        return [folder, .. below];
    }

    public static IReadOnlyList<string> FilesOf(string folder, string extension) =>
        [.. FoldersOf(folder).SelectMany(each => FilesIn(each, extension))];

    // Only the files that the folder holds directly.
    public static IReadOnlyList<string> FilesIn(string folder, string extension) =>
        [
            .. Directory.GetFiles(FullPathOf(folder), "*" + extension)
                .Select(path => $"{folder}/{Path.GetFileName(path)}")
                .Order(StringComparer.Ordinal),
        ];

    public static string FullPathOf(string path) => Path.Combine(RepositoryRoot.Path, path);
}
