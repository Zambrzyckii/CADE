using System.Xml.Linq;

namespace Cade.Tests.Architecture;

public sealed class SolutionStructureTests
{
    [Fact]
    public void No_project_sets_a_package_version()
    {
        var propsFile = Path.Combine(RepositoryRoot.Path, "Directory.Packages.props");
        Assert.True(File.Exists(propsFile), $"{propsFile} does not exist.");
        var central = XDocument.Load(propsFile).Descendants("ManagePackageVersionsCentrally").SingleOrDefault()?.Value;
        Assert.True(central == "true", $"Directory.Packages.props sets ManagePackageVersionsCentrally to '{central}', not 'true'.");

        var withVersion = new[] { "src", "tests" }
            .SelectMany(folder => Directory.GetFiles(Path.Combine(RepositoryRoot.Path, folder), "*.csproj", SearchOption.AllDirectories))
            .SelectMany(file => XDocument.Load(file).Descendants("PackageReference")
                .Where(item => item.Attribute("Version") is not null || item.Element("Version") is not null)
                .Select(item => $"{Path.GetFileName(file)}: {item.Attribute("Include")!.Value}"))
            .ToList();

        Assert.True(
            withVersion.Count == 0,
            $"PackageReference items that set a Version, which Directory.Packages.props must own: [{string.Join(", ", withVersion)}].");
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
            .Append("tests/Cade.Tests/Cade.Tests.csproj");

        var missing = expected.Where(path => !listed.Contains(path)).ToList();

        Assert.True(missing.Count == 0, $"Cade.slnx does not list [{string.Join(", ", missing)}].");
    }
}
