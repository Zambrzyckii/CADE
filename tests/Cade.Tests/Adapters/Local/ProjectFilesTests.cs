using Cade.Adapters.Local.Harness;
using Cade.Application.Verification;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;

namespace Cade.Tests.Adapters.Local;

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
          "specification": { "scenarios": ["spec/**"], "driver": ["steps/**"], "pendingFile": "pending.txt" }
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

    public static TheoryData<string, string> InvalidChecks => new()
    {
        { Verifiers("""{ "name": "Bad Name", "run": "true", "timeoutSeconds": 60 }"""), "check name 'Bad Name' must be lowercase words joined by '-' and at most 40 characters" },
        { Verifiers("""{ "name": "a", "run": "true", "timeoutSeconds": 60 }, { "name": "a", "run": "true", "timeoutSeconds": 60 }"""), "check name 'a' is used twice" },
        { Verifiers("""{ "name": "a", "run": " ", "timeoutSeconds": 60 }"""), "check 'a' needs a run command" },
        { Verifiers("""{ "name": "a", "run": "true", "timeoutSeconds": 0 }"""), "check 'a' timeoutSeconds must be between 1 and 7200" },
    };

    public static TheoryData<string, string> InvalidSidecars => new()
    {
        { Sidecars("""{ "image": "postgres" }"""), "sidecar 'db' image must name a tag" },
        { Sidecars("""{ "connection": { "variable": "CADE_DB", "value": "x" } }"""), "sidecar 'db' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY" },
        { Sidecars("""{ "connection": { "variable": "HTTP_PROXY", "value": "x" } }"""), "sidecar 'db' variable must be upper-case letters, digits and '_' and must not start with CADE_, CLAUDE_ or ANTHROPIC_ or end with _PROXY" },
        { Sidecars("""{ "memoryBytes": 0 }"""), "sidecar 'db' needs memoryBytes and cpus above 0" },
        { Sidecars("""{ "ready": [] }"""), "sidecar 'db' needs a ready command" },
        { Sidecars("""{ "tmpfs": ["data"] }"""), "sidecar 'db' tmpfs paths must be absolute" },
    };

    public void Dispose() => _repo.Dispose();

    private string HarnessPath => Path.Combine(_repo.Path, "harness");

    private GitHarness Harness => new(new HarnessLayout(HarnessPath));

    private static string Verifiers(string checks) => ValidVerifiers.Replace(
        """[ { "name": "backend-tests", "run": "dotnet test", "timeoutSeconds": 1200 } ]""", "[" + checks + "]", StringComparison.Ordinal);

    private static string Sidecars(string overrides)
    {
        var merged = System.Text.Json.Nodes.JsonNode.Parse(ValidSidecars)!;
        var sidecar = merged["sidecars"]![0]!.AsObject();
        foreach (var (key, value) in System.Text.Json.Nodes.JsonNode.Parse(overrides)!.AsObject().ToList())
        {
            sidecar[key] = value?.DeepClone();
        }

        sidecar["name"] = "db";
        return merged.ToJsonString();
    }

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
        var check = Assert.Single(verification.Verifiers);
        Assert.Equal(new CheckCommand("backend-tests", "dotnet test", 1200), check);
        Assert.Equal(new CheckCommand("layers", "node layers.js", 30), Assert.Single(verification.Architecture));
        Assert.Equal(["tests/**"], verification.TestFiles.Select(glob => glob.Pattern));
        Assert.Equal((6, 200, 7, 400), (verification.SizeLimit.ProductionFiles, verification.SizeLimit.ProductionLines, verification.SizeLimit.TestFiles, verification.SizeLimit.TestLines));
        Assert.Equal(["docs/**"], verification.SizeLimit.Ignored.Select(glob => glob.Pattern));
        Assert.Equal(["[Fact"], verification.Integrity.TestCaseMarkers);
        Assert.Equal(["Skip ="], verification.Integrity.SkipMarkers);
        Assert.Equal(["Assert."], verification.Integrity.AssertionMarkers);
        Assert.Equal(["global.json"], verification.Integrity.ConfigFiles.Select(glob => glob.Pattern));
        Assert.NotNull(verification.Specification);
        Assert.Equal(["spec/**"], verification.Specification.Scenarios.Select(glob => glob.Pattern));
        Assert.Equal(["steps/**"], verification.Specification.Driver.Select(glob => glob.Pattern));
        Assert.Equal("pending.txt", verification.Specification.PendingFile);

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
    }

    [Theory]
    [MemberData(nameof(InvalidChecks))]
    public void Invalid_check_is_rejected(string json, string rule)
    {
        Write("verifiers.json", json);

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Equal(
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "verifiers.json")}' is invalid, {rule}.", error.Message);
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
            $"Harness file '{Path.Combine(HarnessPath, "projects", "sample", "sidecars.json")}' is invalid, {rule}.", error.Message);
    }

    [Fact]
    public void Pending_file_inside_the_scenarios_is_rejected()
    {
        Write("verifiers.json", ValidVerifiers.Replace("\"pending.txt\"", "\"spec/pending.txt\"", StringComparison.Ordinal));

        var error = Assert.Throws<InvalidInputException>(() => Harness.ReadVerification(Sample));

        Assert.Contains("specification pendingFile must not match a scenario or driver pattern", error.Message);
    }
}
