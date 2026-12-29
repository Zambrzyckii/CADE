using System.Globalization;
using System.Text.Json;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Kafka;
using Cade.Adapters.Local;
using Cade.Adapters.Local.Harness;
using Cade.Adapters.OpenTelemetry;
using Cade.Adapters.Postgres;
using Cade.Application;
using Cade.Application.Agents;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Policy;
using Cade.Application.Secrets;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Tests.Shared;

public sealed class SharedValuesTests
{
    private static readonly string[] PostgresReady = ["pg_isready"];

    [Fact]
    public void Appsettings_image_is_the_shared_name_and_claude_version()
    {
        var shared = ReadSharedValues();
        var expected = shared["SANDBOX_IMAGE_NAME"] + ":" + shared["CLAUDE_CODE_VERSION"];
        var actual = ReadCadeSetting("Sandbox", "Image");

        Assert.True(actual == expected, $"appsettings.json has {actual}, deploy/cade.env has {expected}");
    }

    [Fact]
    public void Appsettings_proxy_is_the_shared_value()
    {
        var shared = ReadSharedValues();
        var proxy = ReadCadeSetting("Docker", "ProxyUrl");
        var container = ReadCadeSetting("Docker", "ProxyContainer");

        Assert.True(proxy == shared["PROXY_URL"],
            $"appsettings.json has {proxy}, deploy/cade.env has {shared["PROXY_URL"]}");
        Assert.True(container == shared["PROXY_CONTAINER"],
            $"appsettings.json has {container}, deploy/cade.env has {shared["PROXY_CONTAINER"]}");
        Assert.True(DockerTestEnvironment.ProxyContainer == shared["PROXY_CONTAINER"],
            $"DockerTestEnvironment.cs has {DockerTestEnvironment.ProxyContainer}, deploy/cade.env has {shared["PROXY_CONTAINER"]}");
    }

    [Fact]
    public void Test_images_are_the_shared_values()
    {
        var shared = ReadSharedValues();
        var sandbox = shared["SANDBOX_IMAGE_NAME"] + ":" + shared["CLAUDE_CODE_VERSION"];

        Assert.True(TestImages.Sandbox == sandbox, $"TestImages.cs has {TestImages.Sandbox}, deploy/cade.env has {sandbox}");
        Assert.True(TestImages.FakeClaude == shared["FAKE_CLAUDE_IMAGE"],
            $"TestImages.cs has {TestImages.FakeClaude}, deploy/cade.env has {shared["FAKE_CLAUDE_IMAGE"]}");
        Assert.True(TestImages.Alpine == shared["ALPINE_IMAGE"],
            $"TestImages.cs has {TestImages.Alpine}, deploy/cade.env has {shared["ALPINE_IMAGE"]}");
        Assert.True(TestImages.Curl == shared["CURL_IMAGE"],
            $"TestImages.cs has {TestImages.Curl}, deploy/cade.env has {shared["CURL_IMAGE"]}");
        Assert.True(TestImages.Postgres == shared["POSTGRES_IMAGE"],
            $"TestImages.cs has {TestImages.Postgres}, deploy/cade.env has {shared["POSTGRES_IMAGE"]}");
    }

    [Fact]
    public void Compose_names_the_shared_proxy_container()
    {
        var shared = ReadSharedValues();
        var compose = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "deploy", "compose.yaml"));
        var line = "container_name: " + shared["PROXY_CONTAINER"];

        Assert.True(
            compose.Contains(line, StringComparison.Ordinal),
            $"compose.yaml has no line {line}, deploy/cade.env has {shared["PROXY_CONTAINER"]}");
        Assert.False(compose.Contains("cade-sandbox", StringComparison.Ordinal), "compose.yaml still names cade-sandbox");
    }

    [Fact]
    public void Probe_network_is_created_like_a_run_network()
    {
        var shared = ReadSharedValues();
        var helpers = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "scripts", "lib", "docker.sh"));
        var expected = new[]
        {
            "--driver bridge",
            "--internal",
            "-o " + DockerRunNetworks.GatewayModeOption + "=" + DockerRunNetworks.GatewayMode,
            "--label \"$ROLE_LABEL=$RUN_NETWORK_ROLE\""
        };

        foreach (var fragment in expected)
        {
            Assert.True(helpers.Contains(fragment, StringComparison.Ordinal), $"scripts/lib/docker.sh has no {fragment}");
        }

        Assert.True(shared["RUN_NETWORK_ROLE"] == DockerRunNetworks.Role,
            $"deploy/cade.env has {shared["RUN_NETWORK_ROLE"]}, DockerRunNetworks.cs has {DockerRunNetworks.Role}");
        Assert.True(shared["ROLE_LABEL"] == DockerContainerFactory.RoleLabel,
            $"deploy/cade.env has {shared["ROLE_LABEL"]}, DockerContainerFactory.cs has {DockerContainerFactory.RoleLabel}");
    }

    [Fact]
    public void Tmux_is_pinned_with_its_checksum()
    {
        var shared = ReadSharedValues();

        Assert.Matches("^[0-9]+\\.[0-9]+[a-z]?$", shared["TMUX_VERSION"]);
        Assert.Matches("^[0-9a-f]{64}$", shared["TMUX_SHA256"]);
    }

    [Fact]
    public void Every_image_stage_uses_one_base()
    {
        const string Base = "mcr.microsoft.com/dotnet/sdk:10.0-resolute";
        var dockerfile = File.ReadAllLines(Path.Combine(RepositoryRoot.Path, "harness", "image", "Dockerfile"));
        var stages = dockerfile.Where(line => line.StartsWith("FROM ", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(stages);
        foreach (var stage in stages)
        {
            Assert.True(stage.Split(' ')[1] == Base, $"harness/image/Dockerfile has \"{stage}\", expected a stage from {Base}");
        }
    }

    [Fact]
    public void Compose_uses_the_shared_postgres_image()
    {
        var shared = ReadSharedValues();
        var compose = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "deploy", "compose.yaml"));
        var image = "image: " + shared["POSTGRES_IMAGE"];

        Assert.True(
            compose.Contains(image, StringComparison.Ordinal),
            $"compose.yaml has no line {image}, deploy/cade.env has {shared["POSTGRES_IMAGE"]}");
    }

    [Fact]
    public void Claushh_verification_files_are_valid()
    {
        var harness = RealHarness();
        var claushh = RepositoryId.Parse("Zambrzyckii/Claushh");

        var verification = harness.ReadVerification(claushh);
        var sidecar = Assert.Single(harness.ReadSidecars(claushh));

        Assert.Equal(
            ["backend-build", "backend-tests", "web-tests", "web-build"], verification.Checks.Select(check => check.Name));
        Assert.Empty(verification.Architecture);
        Assert.Null(verification.Specification);
        Assert.Equal(["src/Data/Migrations/**"], verification.Review.ShownInFull.Select(glob => glob.Value));
        Assert.Equal(
            ["src/Data/Migrations/*.Designer.cs", "src/Data/Migrations/*ModelSnapshot.cs"],
            verification.Review.NotShown.Select(glob => glob.Value));
        Assert.Equal(["web/package-lock.json"], verification.Review.PackageLocks.Select(glob => glob.Value));
        Assert.Equal("postgres", sidecar.Name);
        Assert.Equal("CLAUSHH_TEST_DATABASE", sidecar.ConnectionVariable);
    }

    [Fact]
    public void Claushh_is_routed_to_its_project()
    {
        var root = Path.Combine(RepositoryRoot.Path, "harness");

        var project = new ProjectRouter(root).ProjectOf(RepositoryId.Parse("Zambrzyckii/Claushh"));

        Assert.Equal("claushh", project?.Value);
    }

    [Fact]
    public void Claushh_policy_is_valid()
    {
        var policy = RealHarness().ReadPolicy(RepositoryId.Parse("Zambrzyckii/Claushh"));

        Assert.Equal(NeverAloneCategory.Configurable, policy.NeverAlone.Select(rule => rule.Category));
        Assert.All(policy.NeverAlone, rule => Assert.NotEmpty(rule.Paths));
        Assert.Equal(["docs", "tests"], policy.Routine.Select(category => category.Name));
        Assert.Equal("code", policy.DefaultCategory);
    }

    [Fact]
    public void Sidecar_variables_cannot_take_the_names_of_the_agent_command_environment()
    {
        var secrets = new SecretSet([new Secret(ClaudeCodeSecretKeys.OAuthToken, "test-claude-token")]);
        var command = new ClaudeCodeCli().BuildCommand(
            new AgentInvocation("Do the thing.", "claude-sonnet-5-5", "high", 30, 2m), secrets);
        var names = command.Environment.Keys.Where(name => name != ClaudeCodeSecretKeys.OAuthToken.Value).ToList();
        Assert.NotEmpty(names);
        using var repo = TempRepo.Create();
        var harnessRoot = Path.Combine(repo.Path, "harness");
        var harness = new GitHarness(new HarnessLayout(harnessRoot, new ProjectRouter(harnessRoot)));
        var project = RepositoryId.Parse("test/sample");
        var directory = Directory.CreateDirectory(Path.Combine(harnessRoot, "projects", "sample")).FullName;
        File.WriteAllText(
            Path.Combine(harnessRoot, ProjectRouter.FileName),
            """{ "projects": [ { "repository": "test/sample", "project": "sample" } ] }""");

        void WriteSidecar(string variable) =>
            File.WriteAllText(Path.Combine(directory, "sidecars.json"), JsonSerializer.Serialize(new
            {
                sidecars = new[]
                {
                    new
                    {
                        name = "db", image = "postgres:17.11", ready = PostgresReady, memoryBytes = 536870912, cpus = 1,
                        connection = new { variable, value = "x" }
                    }
                }
            }));

        WriteSidecar("TEST_DATABASE");
        Assert.Single(harness.ReadSidecars(project));
        foreach (var name in names)
        {
            WriteSidecar(name);

            var error = Assert.Throws<InvalidInputException>(() => harness.ReadSidecars(project));
            Assert.Contains("variable must be upper-case letters", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Claushh_sidecar_uses_the_shared_postgres_image()
    {
        var shared = ReadSharedValues();
        var harness = RealHarness();

        var sidecar = Assert.Single(harness.ReadSidecars(RepositoryId.Parse("Zambrzyckii/Claushh")));

        Assert.True(sidecar.Image.Value == shared["POSTGRES_IMAGE"],
            $"harness/projects/claushh/sidecars.json has {sidecar.Image.Value}, deploy/cade.env has {shared["POSTGRES_IMAGE"]}");
    }

    [Fact]
    public void Panel_reads_the_database_of_the_worker()
    {
        var worker = ReadCadeSetting("Postgres", "ConnectionString");
        var panel = ReadPanelSetting("Postgres", "ConnectionString").GetString();

        Assert.True(panel == worker, $"panelsettings.json has {panel}, appsettings.json has {worker}");
    }

    [Fact]
    public void Panel_port_is_the_shared_value()
    {
        var shared = ReadSharedValues();
        var port = ReadPanelSetting("Panel", "Port").GetInt32().ToString(CultureInfo.InvariantCulture);

        Assert.True(port == shared["PANEL_PORT"],
            $"panelsettings.json has {port}, deploy/cade.env has {shared["PANEL_PORT"]}");
    }

    [Fact]
    public void Panel_night_run_limit_is_the_longest_time_limit_of_the_night()
    {
        var longest = Math.Max(
            ReadWorkerSetting("Sweep", "TimeoutSeconds").GetInt32(), ReadWorkerSetting("Triage", "TimeoutSeconds").GetInt32());
        var limit = ReadPanelSetting("Panel", "NightRunLimitSeconds").GetInt32();

        Assert.True(limit == longest, $"panelsettings.json has {limit}, appsettings.json has {longest}");
    }

    [Fact]
    public void Every_model_of_the_worker_file_is_offered()
    {
        Assert.All(AgentProfileOptions.SectionNames, section =>
        {
            var model = ReadCadeSetting(section.Split(':')[1], "Model");

            Assert.Contains(model, RoleValueChecks.OfferedModels);
        });
    }

    [Fact]
    public void Composed_host_registers_the_shared_secret_keys()
    {
        var shared = ReadSharedValues();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services
            .AddCadeApplication(builder.Configuration)
            .AddCadeQueue(builder.Configuration)
            .AddCadeIntake(builder.Configuration)
            .AddCadeRepositoryCopy(builder.Configuration)
            .AddClaudeCodeAgent()
            .AddDockerSandbox(builder.Configuration)
            .AddFileStorage(builder.Configuration)
            .AddGitWorkspaces()
            .AddMirrorLock()
            .AddGitHarness(builder.Configuration)
            .AddGitHubDelivery(builder.Configuration)
            .AddPostgres(builder.Configuration)
            .AddOpenTelemetryExport(builder.Configuration)
            .AddKafkaRunEvents(builder.Configuration);
        using var host = builder.Build();

        var registered = host.Services.GetServices<RequiredSecret>().Select(secret => secret.Key.Value).Order().ToList();
        var expected = shared["CADE_SECRET_KEYS"].Split(' ', StringSplitOptions.RemoveEmptyEntries).Order().ToList();

        Assert.True(
            registered.SequenceEqual(expected),
            $"The composed host registers [{string.Join(", ", registered)}], deploy/cade.env has [{string.Join(", ", expected)}]");
    }

    private static GitHarness RealHarness()
    {
        var root = Path.Combine(RepositoryRoot.Path, "harness");
        return new GitHarness(new HarnessLayout(root, new ProjectRouter(root)));
    }

    private static Dictionary<string, string> ReadSharedValues()
    {
        var values = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(Path.Combine(RepositoryRoot.Path, "deploy", "cade.env")))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var separator = line.IndexOf('=');
            var value = line[(separator + 1)..];
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            {
                value = value[1..^1];
            }

            values[line[..separator]] = value;
        }

        return values;
    }

    private static string ReadCadeSetting(string section, string name) =>
        ReadWorkerSetting(section, name).GetString()!;

    private static JsonElement ReadWorkerSetting(string section, string name) =>
        ReadSetting("Cade.Worker", "appsettings.json", section, name);

    private static JsonElement ReadPanelSetting(string section, string name) =>
        ReadSetting("Cade.Panel", "panelsettings.json", section, name);

    private static JsonElement ReadSetting(string project, string file, string section, string name)
    {
        var path = Path.Combine(RepositoryRoot.Path, "src", project, file);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("Cade").GetProperty(section).GetProperty(name).Clone();
    }
}
