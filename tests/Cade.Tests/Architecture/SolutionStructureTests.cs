using System.Xml.Linq;

namespace Cade.Tests.Architecture;

public sealed class SolutionStructureTests
{
    private static readonly string[] VersionNames = ["Version", "VersionOverride"];
    private static readonly string[] ProjectFolders = ["src", "tests"];

    [Fact]
    public void No_project_sets_a_package_version()
    {
        var propsFile = Path.Combine(RepositoryRoot.Path, "Directory.Packages.props");
        Assert.True(File.Exists(propsFile), $"{propsFile} does not exist.");
        var props = XDocument.Load(propsFile);
        var central = props.Descendants("ManagePackageVersionsCentrally").SingleOrDefault()?.Value;
        var overrides = props.Descendants("CentralPackageVersionOverrideEnabled").SingleOrDefault()?.Value;
        Assert.True(
            central == "true", $"Directory.Packages.props sets ManagePackageVersionsCentrally to '{central}', not 'true'.");
        Assert.True(
            overrides == "false",
            $"Directory.Packages.props sets CentralPackageVersionOverrideEnabled to '{overrides}', not 'false'.");

        var withVersion = ProjectFolders
            .SelectMany(
                folder => Directory.GetFiles(Path.Combine(RepositoryRoot.Path, folder), "*.csproj", SearchOption.AllDirectories))
            .SelectMany(file => XDocument.Load(file).Descendants("PackageReference")
                .Where(item => VersionNames.Any(name => item.Attribute(name) is not null || item.Element(name) is not null))
                .Select(item => $"{Path.GetFileName(file)}: {item.Attribute("Include")!.Value}"))
            .ToList();

        Assert.True(
            withVersion.Count == 0,
            $"PackageReference items that set a Version or VersionOverride, which Directory.Packages.props must own: [{string.Join(", ", withVersion)}].");
    }

    [Fact]
    public void Shared_build_files_declare_no_references()
    {
        var names = new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" };
        var excluded = new[] { "bin", "obj", "internal", "node_modules", ".angular", "dist" };
        var references = new[] { "PackageReference", "GlobalPackageReference", "ProjectReference" };

        var found = Directory.GetFiles(RepositoryRoot.Path, "*", SearchOption.AllDirectories)
            .Where(file => names.Contains(Path.GetFileName(file)))
            .Select(file => Path.GetRelativePath(RepositoryRoot.Path, file))
            .Where(relative => !relative.Split(Path.DirectorySeparatorChar).Any(excluded.Contains))
            .SelectMany(relative => XDocument.Load(Path.Combine(RepositoryRoot.Path, relative)).Descendants()
                .Where(item => references.Contains(item.Name.LocalName))
                .Select(item =>
                    $"{relative}: {item.Name.LocalName} {item.Attribute("Include")?.Value ?? item.Attribute("Update")?.Value}"))
            .ToList();

        Assert.True(
            found.Count == 0,
            $"Shared build files declare references that would reach every project: [{string.Join(", ", found)}].");
    }

    [Fact]
    public void Solution_lists_every_ruled_project_and_the_tests()
    {
        var solution = XDocument.Load(Path.Combine(RepositoryRoot.Path, "Cade.slnx"));
        var listed = solution.Descendants("Project")
            .Select(project => project.Attribute("Path")!.Value.Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        var expected = ProjectRules.All
            .Select(rule => $"src/{rule.Project}/{rule.Project}.csproj")
            .Append("tests/Cade.Tests/Cade.Tests.csproj")
            .Append("tests/Cade.EndToEnd/Cade.EndToEnd.csproj");

        var missing = expected.Where(path => !listed.Contains(path)).ToList();

        Assert.True(missing.Count == 0, $"Cade.slnx does not list [{string.Join(", ", missing)}].");
    }
}
