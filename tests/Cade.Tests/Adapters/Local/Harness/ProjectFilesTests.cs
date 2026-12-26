using Cade.Adapters.Local.Harness;
using Cade.Application.Verification.Checks;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Adapters.Local.Harness;

public sealed class ProjectFilesTests : IDisposable
{
    private const string ValidVerifiers = """
        {
          "verifiers": [ { "name": "backend-tests", "run": "dotnet test", "timeoutSeconds": 1200 } ],
          "architecture": [ { "name": "layers", "run": "node layers.js", "timeoutSeconds": 30 } ],
          "testFiles": ["tests/**"],
          "sizeLimit": { "productionFiles": 6, "productionLines": 200, "testFiles": 7, "testLines": 400, "ignored": ["docs/**"] },
          "integrity": {
            "testCaseMarkers": ["[Fact"], "skipMarkers": ["Skip ="], "assertionMarkers": ["Assert."], "configFiles": ["global.json"]
          },
          "specification": { "scenarios": ["spec/**"], "driver": ["steps/**"], "pendingFile": "pending.txt" },
          "review": { "shownInFull": ["db/Migrations/**"], "notShown": ["db/Migrations/*.Designer.cs"], "packageLocks": ["web/package-lock.json"] }
        }
        """;

    private const string ValidSidecars = """
        {
          "sidecars": [
            {
              "name": "postgres",
              "image": "postgres:17.11",
              "environment": { "POSTGRES_PASSWORD": "{password}" },
              "ready": ["pg_isready"],
              "tmpfs": ["/var/lib/postgresql/data"],
              "memoryBytes": 536870912,
              "cpus": 1,
              "connection": { "variable": "TEST_DATABASE", "value": "Host=postgres;Password={password}" }
            }
          ]
        }
        """;

    private static readonly RepositoryId Sample = RepositoryId.Parse("test/sample");

    private readonly TempRepo _repo = TempRepo.Create();

    public ProjectFilesTests()
    {
        _repo.Commit(
            "harness/projects.json",
            """{ "projects": [ { "repository": "test/sample", "project": "sample" } ] }""",
            "Add router");
    }

    public static TheoryData<string, string> InvalidChecks => new()
    {
        {
            Verifiers("""{ "name": "Bad Name", "run": "true", "timeoutSeconds": 60 }"""),
            "check name 'Bad Name' must be lowercase words joined by '-' and at most 40 characters"
        },
        {
            Verifiers(
                """{ "name": "a", "run": "true", "timeoutSeconds": 60 }, { "name": "a", "run": "true", "timeoutSeconds": 60 }"""),
            "check name 'a' is used twice"
        },
        { Verifiers("""{ "name": "a", "run": " ", "timeoutSeconds": 60 }"""), "check 'a' needs a run command" },
        {
            Verifiers("""{ "name": "a", "run": "true", "timeoutSeconds": 0 }"""),
            "check 'a' timeoutSeconds must be between 1 and 7200"
        },
    };

    public static TheoryData<string, string> InvalidVerifierFiles => new()
    {
        { Verifiers(""), "verifiers must hold at least one check" },
        { WithVerifiersReplaced("\"productionFiles\": 6", "\"productionFiles\": 0"), "sizeLimit values must be at least 1" },
        {
            WithVerifiersReplaced("\"skipMarkers\": [\"Skip =\"]", "\"skipMarkers\": [\"\"]"),
            "skipMarkers must not hold an empty marker"
        },
        {
            WithVerifiersReplaced("\"pending.txt\"", "\"../pending.txt\""),
            "specification pendingFile must be a relative path without '..'"
        },
        {
            WithVerifiersReplaced("\"testFiles\": [\"tests/**\"]", "\"testFiles\": [\"\"]"),
            "Path pattern '' is invalid, it is empty"
        },
        {
            WithVerifiersReplaced("\"shownInFull\": [\"db/Migrations/**\"]", "\"shownInFull\": [\"/db\"]"),
            "Path pattern '/db' is invalid, it must not start with '/'"
        },
        {
            WithVerifiersReplaced("\"notShown\": [\"db/Migrations/*.Designer.cs\"]", "\"notShown\": [\"a/../b\"]"),
            "Path pattern 'a/../b' is invalid, it must not hold a '..' segment"
        },
        {
            WithVerifiersReplaced("\"packageLocks\": [\"web/package-lock.json\"]", "\"packageLocks\": [\"\"]"),
            "Path pattern '' is invalid, it is empty"
        },
    };

    public static TheoryData<string, string> NullEntries => new()
    {
        {
            Verifiers("null"),
            NullElement("Cade.Adapters.Local.Harness.Verification.CheckDocument", "$.verifiers", 1, 21)
        },
        {
            WithVerifiersReplaced("\"testFiles\": [\"tests/**\"]", "\"testFiles\": [null]"),
            NullElement("System.String", "$.testFiles", 3, 21)
        },
        {
            WithVerifiersReplaced("\"ignored\": [\"docs/**\"]", "\"ignored\": [null]"),
            NullElement("System.String", "$.sizeLimit.ignored", 4, 114)
        },
        {
            WithVerifiersReplaced("\"testCaseMarkers\": [\"[Fact\"]", "\"testCaseMarkers\": [null]"),
            NullElement("System.String", "$.integrity.testCaseMarkers", 6, 29)
        },
        {
            WithVerifiersReplaced("\"configFiles\": [\"global.json\"]", "\"configFiles\": [null]"),
            NullElement("System.String", "$.integrity.configFiles", 6, 115)
        },
        {
            WithVerifiersReplaced("\"scenarios\": [\"spec/**\"]", "\"scenarios\": [null]"),
            NullElement("System.String", "$.specification.scenarios", 8, 40)
        },
        {
            WithVerifiersReplaced("\"shownInFull\": [\"db/Migrations/**\"]", "\"shownInFull\": [null]"),
            NullElement("System.String", "$.review.shownInFull", 9, 35)
        },
        {
            WithVerifiersReplaced("\"notShown\": [\"db/Migrations/*.Designer.cs\"]", "\"notShown\": [null]"),
            NullElement("System.String", "$.review.notShown", 9, 69)
        },
        {
            WithVerifiersReplaced("\"packageLocks\": [\"web/package-lock.json\"]", "\"packageLocks\": [null]"),
            NullElement("System.String", "$.review.packageLocks", 9, 118)
        },
    };

    public static TheoryData<string, string> NullSidecarEntries => new()
    {
        {
            """{ "sidecars": [null] }""",
            NullElement("Cade.Adapters.Local.Harness.Sidecars.SidecarDocument", "$.sidecars", 0, 20)
        },
        { Sidecars("""{ "ready": [null] }"""), NullElement("System.String", "$.sidecars[0].ready", 0, 114) },
        { Sidecars("""{ "tmpfs": [null] }"""), NullElement("System.String", "$.sidecars[0].tmpfs", 0, 137) },
        { Sidecars("""{ "environment": { "X": null } }"""), "sidecar 'db' environment must not hold null" },
    };

    public static TheoryData<string, string, string> NullElements => new()
    {
        {
            Path.Combine("projects", "sample", "policy.json"),
            """{ "neverAlone": [ { "category": "dependencies", "paths": [null] } ], "defaultCategory": "code" }""",
            NullElement("System.String", "$.neverAlone[0].paths", 0, 63)
        },
        {
            Path.Combine("projects", "sample", "verifiers.json"),
            WithVerifiersReplaced("\"architecture\": [", "\"architecture\": [null, "),
            NullElement("Cade.Adapters.Local.Harness.Verification.CheckDocument", "$.architecture", 2, 95)
        },
        {
            Path.Combine("projects", "sample", "policy.json"),
            """{ "neverAlone": [null], "defaultCategory": "code" }""",
            NullElement("Cade.Adapters.Local.Harness.Policy.NeverAloneDocument", "$.neverAlone", 0, 22)
        },
        {
            Path.Combine("projects", "sample", "policy.json"),
            """{ "routine": [null], "defaultCategory": "code" }""",
            NullElement("Cade.Adapters.Local.Harness.Policy.RoutineDocument", "$.routine", 0, 19)
        },
        {
            Path.Combine("projects", "sample", "sidecars.json"),
            Sidecars("{}").Replace("}]}", "},null]}", StringComparison.Ordinal),
            NullElement("Cade.Adapters.Local.Harness.Sidecars.SidecarDocument", "$.sidecars", 0, 285)
        },
        {
            ProjectRouter.FileName,
            """{ "projects": [null] }""",
            NullElement("Cade.Adapters.Local.Harness.RouterEntry", "$.projects", 0, 20)
        },
    };

    public static TheoryData<string, string> InvalidSidecars => new()
    {
        { Sidecars("""{ "name": "Bad Name" }"""), "sidecar name 'Bad Name' must be lowercase words joined by '-'" },
        { Sidecars("{}", "{}"), "sidecar name 'db' is used twice" },
        { Sidecars("{}", """{ "name": "cache" }"""), "variable 'TEST_DATABASE' is used twice" },
        { Sidecars("""{ "image": "postgres" }"""), "sidecar 'db' image must name a tag" },
        { Sidecars("""{ "connection": { "variable": "CADE_DB", "value": "x" } }"""), "sidecar 'db' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY and must not be BASH_DEFAULT_TIMEOUT_MS or BASH_MAX_TIMEOUT_MS" },
        { Sidecars("""{ "connection": { "variable": "HTTP_PROXY", "value": "x" } }"""), "sidecar 'db' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY and must not be BASH_DEFAULT_TIMEOUT_MS or BASH_MAX_TIMEOUT_MS" },
        { Sidecars("""{ "connection": { "variable": "BASH_DEFAULT_TIMEOUT_MS", "value": "x" } }"""), "sidecar 'db' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY and must not be BASH_DEFAULT_TIMEOUT_MS or BASH_MAX_TIMEOUT_MS" },
        { Sidecars("""{ "connection": { "variable": "BASH_MAX_TIMEOUT_MS", "value": "x" } }"""), "sidecar 'db' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY and must not be BASH_DEFAULT_TIMEOUT_MS or BASH_MAX_TIMEOUT_MS" },
        { Sidecars("""{ "memoryBytes": 0 }"""), "sidecar 'db' needs memoryBytes and cpus above 0" },
        { Sidecars("""{ "ready": [] }"""), "sidecar 'db' needs a ready command" },
        { Sidecars("""{ "tmpfs": ["data"] }"""), "sidecar 'db' tmpfs paths must be absolute" },
    };

    public void Dispose() => _repo.Dispose();

    private string HarnessPath => Path.Combine(_repo.Path, "harness");

    private GitHarness Harness => new(new HarnessLayout(HarnessPath, new ProjectRouter(HarnessPath)));

    private static string Verifiers(string checks) => ValidVerifiers.Replace(
        """[ { "name": "backend-tests", "run": "dotnet test", "timeoutSeconds": 1200 } ]""", "[" + checks + "]",
        StringComparison.Ordinal);

    private static string Sidecars(params string[] overrides)
    {
        var merged = System.Text.Json.Nodes.JsonNode.Parse(ValidSidecars)!;
        var template = merged["sidecars"]![0]!.AsObject();
        var sidecars = new System.Text.Json.Nodes.JsonArray();
        foreach (var overrideJson in overrides)
        {
            var sidecar = template.DeepClone().AsObject();
            sidecar["name"] = "db";
            foreach (var (key, value) in System.Text.Json.Nodes.JsonNode.Parse(overrideJson)!.AsObject().ToList())
            {
                sidecar[key] = value?.DeepClone();
            }

            sidecars.Add(sidecar);
        }

        merged["sidecars"] = sidecars;
        return merged.ToJsonString();
    }

    private static string WithVerifiersReplaced(string old, string replacement) =>
        ValidVerifiers.Replace(old, replacement, StringComparison.Ordinal);

    private static string NullElement(string elementType, string listPath, int line, int position) =>
        $"it is not valid JSON: The JSON value could not be converted to System.Collections.Generic.List`1[{elementType}]. "
        + $"Path: {listPath} | LineNumber: {line} | BytePositionInLine: {position}";

    private object? Read(string file) => Path.GetFileName(file) switch
    {
        "verifiers.json" => Harness.ReadVerification(Sample),
        "policy.json" => Harness.ReadPolicy(Sample),
        "sidecars.json" => Harness.ReadSidecars(Sample),
        _ => Harness.ProjectOf(Sample),
    };

    private void Write(string name, string content)
    {
        var path = Path.Combine(HarnessPath, "projects", "sample", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void Valid_files_are_read()
    {
        Write("verifiers.json", ValidVerifiers);
        Write("sidecars.json", ValidSidecars);

        var verification = Harness.ReadVerification(Sample);
        var sidecar = Assert.Single(Harness.ReadSidecars(Sample));

        Assert.Equal("sample", verification.Project);
        var check = Assert.Single(verification.Checks);
        Assert.Equal(new CheckCommand("backend-tests", "dotnet test", 1200), check);
        Assert.Equal(new CheckCommand("layers", "node layers.js", 30), Assert.Single(verification.Architecture));
        Assert.Equal(["tests/**"], verification.TestFiles.Select(glob => glob.Value));
        Assert.Equal(
            (6, 200, 7, 400),
            (verification.SizeLimit.ProductionFiles, verification.SizeLimit.ProductionLines, verification.SizeLimit.TestFiles,
                verification.SizeLimit.TestLines));
        Assert.Equal(["docs/**"], verification.SizeLimit.Ignored.Select(glob => glob.Value));
        Assert.Equal(["[Fact"], verification.Integrity.TestCaseMarkers);
        Assert.Equal(["Skip ="], verification.Integrity.SkipMarkers);
        Assert.Equal(["Assert."], verification.Integrity.AssertionMarkers);
        Assert.Equal(["global.json"], verification.Integrity.ConfigFiles.Select(glob => glob.Value));
        Assert.NotNull(verification.Specification);
        Assert.Equal(["spec/**"], verification.Specification.Scenarios.Select(glob => glob.Value));
        Assert.Equal(["steps/**"], verification.Specification.Driver.Select(glob => glob.Value));
        Assert.Equal("pending.txt", verification.Specification.PendingFile);
        Assert.Equal(["db/Migrations/**"], verification.Review.ShownInFull.Select(glob => glob.Value));
        Assert.Equal(["db/Migrations/*.Designer.cs"], verification.Review.NotShown.Select(glob => glob.Value));
        Assert.Equal(["web/package-lock.json"], verification.Review.PackageLocks.Select(glob => glob.Value));

        Assert.Equal("postgres", sidecar.Name);
        Assert.Equal("postgres:17.11", sidecar.Image.Value);
        Assert.Equal("{password}", sidecar.Environment["POSTGRES_PASSWORD"]);
        Assert.Equal(["pg_isready"], sidecar.Ready);
        Assert.Equal(["/var/lib/postgresql/data"], sidecar.Tmpfs);
        Assert.Equal(536870912, sidecar.Limits.MemoryBytes);
        Assert.Equal(1, sidecar.Limits.Cpus);
        Assert.Equal("TEST_DATABASE", sidecar.ConnectionVariable);
        Assert.Equal("Host=postgres;Password={password}", sidecar.ConnectionValue);
    }

    [Fact]
    public void Optional_parts_default_to_empty_and_null()
    {
        Write("verifiers.json", """
            {
              "verifiers": [ { "name": "ok", "run": "true", "timeoutSeconds": 60 } ],
              "testFiles": [],
              "sizeLimit": { "productionFiles": 1, "productionLines": 1, "testFiles": 1, "testLines": 1 },
              "integrity": { "testCaseMarkers": [], "skipMarkers": [], "assertionMarkers": [], "configFiles": [] }
            }
            """);

        var verification = Harness.ReadVerification(Sample);

        Assert.Empty(verification.Architecture);
        Assert.Empty(verification.SizeLimit.Ignored);
        Assert.Null(verification.Specification);
        Assert.Empty(verification.Review.ShownInFull);
        Assert.Empty(verification.Review.NotShown);
        Assert.Empty(verification.Review.PackageLocks);
    }

    [Fact]
    public void Review_object_may_hold_only_some_lists()
    {
        Write("verifiers.json", WithVerifiersReplaced(
            "\"review\": { \"shownInFull\": [\"db/Migrations/**\"], \"notShown\": [\"db/Migrations/*.Designer.cs\"], \"packageLocks\": [\"web/package-lock.json\"] }",
            "\"review\": { \"packageLocks\": [\"web/package-lock.json\"] }"));

        var review = Harness.ReadVerification(Sample).Review;

        Assert.Empty(review.ShownInFull);
        Assert.Empty(review.NotShown);
        Assert.Equal(["web/package-lock.json"], review.PackageLocks.Select(glob => glob.Value));
    }

    [Theory]
    [InlineData("\"review\": null")]
    [InlineData("\"review\": { \"shownInFull\": null }")]
    [InlineData("\"review\": { \"shownInfull\": [] }")]
    public void Malformed_review_object_is_rejected(string review)
    {
        var json = ValidVerifiers[..ValidVerifiers.IndexOf("\"review\"", StringComparison.Ordinal)] + review + "\n}";
        Write("verifiers.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Contains("is invalid, it is not valid JSON: ", error.Message);
    }

    [Fact]
    public void Missing_verifiers_file_names_its_path()
    {
        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "verifiers.json")}' does not exist.", error.Message);
    }

    [Fact]
    public void Unknown_key_is_rejected()
    {
        Write("verifiers.json", ValidVerifiers.Replace("\"verifiers\"", "\"verifierz\"", StringComparison.Ordinal));

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Contains(Path.Combine("projects", "sample", "verifiers.json"), error.Message);
        Assert.Contains("is invalid, it is not valid JSON: ", error.Message);
        Assert.Contains("verifierz", error.Message);
    }

    [Fact]
    public void Extra_key_next_to_valid_keys_is_rejected()
    {
        Write("verifiers.json", WithVerifiersReplaced("\"testFiles\"", "\"extraKey\": 1, \"testFiles\""));

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Contains("is invalid, it is not valid JSON: ", error.Message);
        Assert.Contains("extraKey", error.Message);
    }

    [Theory]
    [MemberData(nameof(InvalidChecks))]
    public void Invalid_check_is_rejected(string json, string rule)
    {
        Write("verifiers.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "verifiers.json")}' is invalid, {rule}.",
            error.Message);
    }

    [Theory]
    [MemberData(nameof(InvalidVerifierFiles))]
    public void Invalid_verifiers_file_is_rejected(string json, string rule)
    {
        Write("verifiers.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "verifiers.json")}' is invalid, {rule}.",
            error.Message);
    }

    [Theory]
    [MemberData(nameof(NullEntries))]
    public void Null_entry_in_a_verifiers_list_is_rejected(string json, string rule)
    {
        Write("verifiers.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "verifiers.json")}' is invalid, {rule}.",
            error.Message);
    }

    [Theory]
    [MemberData(nameof(NullSidecarEntries))]
    public void Null_entry_in_a_sidecar_file_is_rejected(string json, string rule)
    {
        Write("sidecars.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadSidecars(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "sidecars.json")}' is invalid, {rule}.",
            error.Message);
    }

    [Theory]
    [MemberData(nameof(NullElements))]
    public void Null_element_is_refused_in_each_list_kind(string file, string json, string rule)
    {
        var path = Path.Combine(HarnessPath, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);

        var error = Assert.Throws<InvalidInputException>(() => Read(file));

        Assert.Equal($"Harness file '{path}' is invalid, {rule}.", error.Message);
    }

    [Fact]
    public void Missing_sidecars_file_means_no_sidecars()
    {
        Assert.Empty(Harness.ReadSidecars(Sample));
    }

    [Theory]
    [MemberData(nameof(InvalidSidecars))]
    public void Invalid_sidecar_is_rejected(string json, string rule)
    {
        Write("sidecars.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadSidecars(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "sidecars.json")}' is invalid, {rule}.",
            error.Message);
    }

    [Fact]
    public void Pending_file_inside_the_scenarios_is_rejected()
    {
        Write("verifiers.json", ValidVerifiers.Replace("\"pending.txt\"", "\"spec/pending.txt\"", StringComparison.Ordinal));

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Contains("specification pendingFile must not match a scenario or driver pattern", error.Message);
    }
}
