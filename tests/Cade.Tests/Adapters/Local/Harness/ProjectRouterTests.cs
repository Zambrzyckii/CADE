using Cade.Adapters.Local.Harness;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class ProjectRouterTests : IDisposable
{
    private const string Valid = """{ "projects": [ { "repository": "Zambrzyckii/Claushh", "project": "claushh" } ] }""";

    private readonly TempDir _harness = new();

    public static TheoryData<string, string> InvalidFiles => new()
    {
        {
            """{ "projects": [ { "repository": "Owner/Name", "project": "one" }, { "repository": "owner/name", "project": "two" } ] }""",
            "repository 'owner/name' is listed twice"
        },
        {
            """{ "projects": [ { "repository": "owner/one", "project": "same" }, { "repository": "owner/two", "project": "same" } ] }""",
            "project 'same' is listed twice"
        },
        {
            """{ "projects": [ { "repository": "owner/name", "project": "Claushh" } ] }""",
            "project 'Claushh' must be lowercase words joined by '-'"
        },
        {
            """{ "projects": [ { "repository": "claushh", "project": "claushh" } ] }""",
            "Repository 'claushh' is invalid, it must be written as <owner>/<name>"
        },
        {
            """{ "projectz": [] }""",
            "it is not valid JSON: "
        },
    };

    public void Dispose() => _harness.Dispose();

    private string RouterPath => Path.Combine(_harness.Path, ProjectRouter.FileName);

    private ProjectRouter Router => new(_harness.Path);

    private void Write(string json) => File.WriteAllText(RouterPath, json);

    [Fact]
    public void Repository_maps_to_its_project()
    {
        Write(Valid);

        Assert.Equal("claushh", Router.ProjectOf(RepositoryId.Parse("Zambrzyckii/Claushh"))?.Value);
    }

    [Fact]
    public void Lookup_ignores_letter_case()
    {
        Write(Valid);

        Assert.Equal("claushh", Router.ProjectOf(RepositoryId.Parse("zambrzyckii/claushh"))?.Value);
    }

    [Fact]
    public void Unlisted_repository_has_no_project()
    {
        Write(Valid);

        Assert.Null(Router.ProjectOf(RepositoryId.Parse("owner/other")));
    }

    [Theory]
    [MemberData(nameof(InvalidFiles))]
    public void Invalid_router_file_is_rejected(string json, string rule)
    {
        Write(json);

        var error = Assert.Throws<InvalidInputException>(() => Router.ProjectOf(RepositoryId.Parse("owner/name")));

        Assert.StartsWith($"Harness file '{RouterPath}' is invalid, {rule}", error.Message, StringComparison.Ordinal);
        Assert.EndsWith(".", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_router_file_names_its_path()
    {
        var error = Assert.Throws<InvalidInputException>(() => Router.ProjectOf(RepositoryId.Parse("owner/name")));

        Assert.Equal($"Harness file '{RouterPath}' does not exist.", error.Message);
    }
}
