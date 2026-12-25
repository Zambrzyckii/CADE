using System.Buffers;
using System.Text.RegularExpressions;

namespace Cade.Tests.Architecture;

public sealed partial class DocPathTests
{
    private const string Client = "src/Cade.Panel/Client";

    private static readonly string[] Roots = ["src/", "tests/", "scripts/", "harness/", "deploy/", "docs/"];
    private static readonly SearchValues<char> PatternCharacters = SearchValues.Create(" *<>{}");

    /// <summary>Texts that are an example of a path, or a path of a target repository.</summary>
    private static readonly string[] Examples =
    [
        "src/Playground/",
        "src/Data/ClaushhDbContext.cs",
        "docs/ARCHITECTURE.md",
        "tests/a/b.cs",
        "docs/a/b.md",
        "docs/a.md",
        "tests/a.test",
    ];

    /// <summary>A path may be relative to the client of the panel, because the page of the panel names its files so.</summary>
    [Fact]
    public void Docs_name_only_paths_that_exist()
    {
        var pages = Directory.GetFiles(Path.Combine(RepositoryRoot.Path, "docs"), "*.md", SearchOption.AllDirectories)
            .Select(page => Path.GetRelativePath(RepositoryRoot.Path, page))
            .Order(StringComparer.Ordinal)
            .Prepend("CLAUDE.md");

        var missing = pages
            .SelectMany(page => File.ReadLines(Path.Combine(RepositoryRoot.Path, page))
                .SelectMany((text, index) => PathsIn(text).Select(path => (Path: path, Place: $"{page}:{index + 1}"))))
            .Where(named => !Examples.Contains(named.Path) && !Exists(named.Path))
            .Select(named => $"{named.Place} {named.Path}")
            .ToList();

        Assert.True(
            missing.Count == 0,
            $"Paths that the docs name and that are neither a file nor a folder: [{string.Join(", ", missing)}].");
    }

    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex CodeText();

    [GeneratedRegex(@":\d+(-\d+)?$")]
    private static partial Regex LineSuffix();

    private static IEnumerable<string> PathsIn(string line) =>
        CodeText().Matches(line)
            .Select(match => match.Groups[1].Value)
            .Where(text => Roots.Any(root => text.StartsWith(root, StringComparison.Ordinal)))
            .Where(text => text.AsSpan().IndexOfAny(PatternCharacters) < 0)
            .Select(text => LineSuffix().Replace(text, string.Empty));

    private static bool Exists(string path) =>
        new[] { path, $"{Client}/{path}" }
            .Select(candidate => Path.Combine(RepositoryRoot.Path, candidate))
            .Any(candidate => File.Exists(candidate) || Directory.Exists(candidate));
}
