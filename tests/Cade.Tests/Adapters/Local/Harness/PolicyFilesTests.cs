using Cade.Adapters.Local.Harness;
using Cade.Application.Policy;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class PolicyFilesTests : IDisposable
{
    private const string ValidPolicy = """
        {
          "neverAlone": [
            { "category": "workflows-or-ci", "paths": [".github/**"] },
            { "category": "dependencies", "paths": ["**/*.csproj", "global.json"] }
          ],
          "routine": [
            { "name": "docs", "onlyPaths": ["docs/**", "*.md"], "kinds": ["chore", "spec"], "labels": ["docs"], "maxLines": 80 },
            { "name": "tests", "onlyPaths": ["tests/**"] }
          ],
          "defaultCategory": "code"
        }
        """;

    private static readonly RepositoryId Sample = RepositoryId.Parse("test/sample");

    private readonly TempRepo _repo = TempRepo.Create();

    public PolicyFilesTests()
    {
        _repo.Commit(
            "harness/projects.json",
            """{ "projects": [ { "repository": "test/sample", "project": "sample" } ] }""",
            "Add router");
    }

    public static TheoryData<string, string> InvalidPolicies => new()
    {
        {
            """{ "neverAlone": [ { "category": "weakened-tests", "paths": ["tests/**"] } ], "defaultCategory": "code" }""",
            "category 'weakened-tests' does not take paths, the categories that do are workflows-or-ci, dependencies, migrations, auth-or-secrets, deleted-files-or-public-api, harness"
        },
        {
            """{ "neverAlone": [ { "category": "ci", "paths": ["x"] } ], "defaultCategory": "code" }""",
            "category 'ci' does not take paths, the categories that do are workflows-or-ci, dependencies, migrations, auth-or-secrets, deleted-files-or-public-api, harness"
        },
        {
            """{ "neverAlone": [ { "category": "dependencies", "paths": ["a"] }, { "category": "dependencies", "paths": ["b"] } ], "defaultCategory": "code" }""",
            "category 'dependencies' is listed twice"
        },
        {
            """{ "neverAlone": [ { "category": "migrations", "paths": [] } ], "defaultCategory": "code" }""",
            "category 'migrations' needs at least one path"
        },
        {
            """{ "neverAlone": [ { "category": "migrations", "paths": ["/abs"] } ], "defaultCategory": "code" }""",
            "Path pattern '/abs' is invalid, it must not start with '/'"
        },
        {
            """{ "routine": [ { "name": "Docs" } ], "defaultCategory": "code" }""",
            "routine category 'Docs' must be lowercase words joined by '-'"
        },
        {
            """{ "routine": [ { "name": "dependencies" } ], "defaultCategory": "code" }""",
            "routine category 'dependencies' uses a never-alone name"
        },
        {
            """{ "routine": [ { "name": "docs", "maxLines": 5 }, { "name": "docs", "maxLines": 5 } ], "defaultCategory": "code" }""",
            "routine category 'docs' is listed twice"
        },
        {
            """{ "routine": [ { "name": "docs" } ], "defaultCategory": "code" }""",
            "routine category 'docs' needs at least one condition"
        },
        {
            """{ "routine": [ { "name": "docs", "kinds": ["bug"] } ], "defaultCategory": "code" }""",
            "routine category 'docs' kind 'bug' must be one of spec, feature, fix, chore"
        },
        {
            """{ "routine": [ { "name": "docs", "maxLines": 0 } ], "defaultCategory": "code" }""",
            "routine category 'docs' maxLines must be at least 1"
        },
        {
            """{ "routine": [ { "name": "docs", "labels": [" "] } ], "defaultCategory": "code" }""",
            "routine category 'docs' has an empty label"
        },
        {
            """{ "defaultCategory": "Code" }""",
            "defaultCategory 'Code' must be lowercase words joined by '-' and not a never-alone name"
        },
        {
            """{ "defaultCategory": "harness" }""",
            "defaultCategory 'harness' must be lowercase words joined by '-' and not a never-alone name"
        },
    };

    public void Dispose() => _repo.Dispose();

    private string HarnessPath => Path.Combine(_repo.Path, "harness");

    private string PolicyPath => Path.Combine(HarnessPath, "projects", "sample", "policy.json");

    private GitHarness Harness => new(new HarnessLayout(HarnessPath, new ProjectRouter(HarnessPath)));

    private void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PolicyPath)!);
        File.WriteAllText(PolicyPath, json);
    }

    [Fact]
    public void Valid_policy_is_read()
    {
        Write(ValidPolicy);

        var policy = Harness.ReadPolicy(Sample);

        Assert.Equal("code", policy.DefaultCategory);
        Assert.Equal(["workflows-or-ci", "dependencies"], policy.NeverAlone.Select(rule => rule.Category));
        Assert.Equal([".github/**"], policy.NeverAlone[0].Paths.Select(glob => glob.Value));
        Assert.Equal(["**/*.csproj", "global.json"], policy.NeverAlone[1].Paths.Select(glob => glob.Value));
        Assert.Equal(["docs", "tests"], policy.Routine.Select(category => category.Name));
        var docs = policy.Routine[0];
        Assert.Equal(["docs/**", "*.md"], docs.OnlyPaths.Select(glob => glob.Value));
        Assert.Equal([TaskKind.Chore, TaskKind.Spec], docs.Kinds);
        Assert.Equal(["docs"], docs.Labels);
        Assert.Equal(80, docs.MaxLines);
        var tests = policy.Routine[1];
        Assert.Empty(tests.Kinds);
        Assert.Empty(tests.Labels);
        Assert.Null(tests.MaxLines);
    }

    [Fact]
    public void Empty_lists_may_be_left_out()
    {
        Write("""{ "defaultCategory": "code" }""");

        var policy = Harness.ReadPolicy(Sample);

        Assert.Equal("code", policy.DefaultCategory);
        Assert.Empty(policy.NeverAlone);
        Assert.Empty(policy.Routine);
    }

    [Theory]
    [MemberData(nameof(InvalidPolicies))]
    public void Invalid_policy_is_rejected(string json, string rule)
    {
        Write(json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadPolicy(Sample));

        Assert.Equal($"Harness file '{PolicyPath}' is invalid, {rule}.", error.Message);
    }

    [Fact]
    public void Missing_policy_file_names_its_path()
    {
        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadPolicy(Sample));

        Assert.Equal($"Harness file '{PolicyPath}' does not exist.", error.Message);
    }
}
