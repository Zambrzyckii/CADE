using System.Reflection;
using System.Xml.Linq;

namespace Cade.Tests.Architecture;

public sealed class DependencyRulesTests
{
    public static TheoryData<string> Projects { get; } = new(ProjectRules.All.Select(rule => rule.Project));

    [Fact]
    public void Every_source_project_has_a_rule()
    {
        var sourceDirectory = Path.Combine(RepositoryRoot.Path, "src");
        var projects = Directory.GetFiles(sourceDirectory, "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Order(StringComparer.Ordinal)
            .ToList();
        var ruled = ProjectRules.All.Select(rule => rule.Project).Order(StringComparer.Ordinal).ToList();

        var withoutRule = projects.Except(ruled).ToList();
        var withoutProject = ruled.Except(projects).ToList();

        Assert.True(
            withoutRule.Count == 0 && withoutProject.Count == 0,
            $"Projects under src without a rule in ProjectRules.All: [{string.Join(", ", withoutRule)}]. "
            + $"Rules without a project under src: [{string.Join(", ", withoutProject)}].");
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void Project_file_declares_only_allowed_references(string project)
    {
        var rule = RuleOf(project);
        var declared = ReadProjectFile(project);

        var projects = declared.Projects.Except(rule.Projects).ToList();
        var packages = declared.Packages.Except(rule.Packages).ToList();

        Assert.True(
            projects.Count == 0 && packages.Count == 0,
            $"{project}.csproj declares project references [{string.Join(", ", projects)}] "
            + $"and package references [{string.Join(", ", packages)}] that its rule does not allow.");
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void Compiled_assembly_references_only_allowed_assemblies(string project)
    {
        var rule = RuleOf(project);
        var frameworkDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

        var referenced = Assembly.Load(new AssemblyName(project)).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !File.Exists(Path.Combine(frameworkDirectory, name + ".dll")));
        var notAllowed = referenced
            .Where(name => !rule.Assemblies.Any(allowed => ProjectRules.Allows(allowed, name)))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            notAllowed.Count == 0,
            $"{project}.dll references [{string.Join(", ", notAllowed)}] outside the shared framework, "
            + "and its rule does not allow them.");
    }

    [Theory]
    [InlineData("Docker.DotNet.Enhanced", "Cade.Adapters.Docker")]
    [InlineData("LibGit2Sharp", "Cade.Adapters.Local")]
    [InlineData("Octokit", "Cade.Adapters.GitHub")]
    [InlineData("Npgsql", "Cade.Adapters.Postgres")]
    [InlineData("Dapper", "Cade.Adapters.Postgres")]
    [InlineData("OpenTelemetry.Extensions.Hosting", "Cade.Adapters.OpenTelemetry")]
    [InlineData("OpenTelemetry.Exporter.OpenTelemetryProtocol", "Cade.Adapters.OpenTelemetry")]
    [InlineData("Confluent.Kafka", "Cade.Adapters.Kafka")]
    public void Technology_package_is_declared_by_exactly_one_project(string package, string owner)
    {
        var declaring = Directory.GetFiles(Path.Combine(RepositoryRoot.Path, "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(file => ReadPackages(file).Contains(package))
            .Select(Path.GetFileNameWithoutExtension)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            declaring.SequenceEqual([owner]),
            $"{package} must be declared only by {owner}, but it is declared by [{string.Join(", ", declaring)}].");
    }

    private static ProjectRule RuleOf(string project) => ProjectRules.All.Single(rule => rule.Project == project);

    private static (IReadOnlyList<string> Projects, IReadOnlyList<string> Packages) ReadProjectFile(string project)
    {
        var file = Path.Combine(RepositoryRoot.Path, "src", project, project + ".csproj");
        Assert.True(File.Exists(file), $"The project file {file} does not exist.");

        var document = XDocument.Load(file);
        var projects = document.Descendants("ProjectReference")
            .Select(item => Path.GetFileNameWithoutExtension(item.Attribute("Include")!.Value.Replace('\\', '/')))
            .ToList();
        return (projects, ReadPackages(file));
    }

    private static List<string> ReadPackages(string file) =>
        XDocument.Load(file).Descendants("PackageReference")
            .Select(item => item.Attribute("Include")!.Value)
            .ToList();
}
