using System.Text.Json;
using System.Text.Json.Nodes;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Kafka;
using Cade.Adapters.Local;
using Cade.Adapters.OpenTelemetry;
using Cade.Adapters.Postgres;
using Cade.Application;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Domain.Repositories;
using Cade.Worker.CommandLine;
using Cade.Worker.Hosting;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Tests.Support.CommandLine;

internal sealed class CommandLineFixture : IDisposable
{
    public const string RepositoryName = "test/sample";

    private const string ValidSecrets = "CLAUDE_CODE_OAUTH_TOKEN=test-claude-token\nCADE_GITHUB_TOKEN=test-github-token\n";
    private const string ValidTask =
        "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";
    private const string UnusedDatabase = "Host=127.0.0.1;Port=55432;Database=cade_unused;Username=cade";

    private readonly TempDir _root = new();
    private readonly TempDir _config = new();
    private readonly TempRepo _harness = TempRepo.Create();
    private readonly TempRepo _seed = TempRepo.Create();
    private readonly TempRepo _remote = TempRepo.Create(bare: true);
    private readonly JsonObject _settings;

    public CommandLineFixture()
    {
        _harness.Commit("harness/projects/sample/CLAUDE.md", "Sample.\n", "Add sample project");
        _harness.Commit(
            "harness/projects.json",
            """{ "projects": [ { "repository": "test/sample", "project": "sample" }, { "repository": "test/other", "project": "other" } ] }""",
            "Add router");
        _harness.Commit("harness/projects/sample/policy.json", """{ "defaultCategory": "change" }""", "Add sample policy");
        _harness.Commit("harness/projects/sample/verifiers.json", SampleRun.VerifiersJson, "Add sample verifiers");
        _harness.Commit("harness/prompts/task.md", SampleRun.TaskTemplate, "Add prompt");
        _harness.Commit("harness/prompts/fix.md", SampleRun.FixTemplate, "Add fix prompt");
        _harness.Commit("harness/prompts/continue.md", SampleRun.ContinueTemplate, "Add continue prompt");
        _harness.Commit("harness/prompts/review.md", SampleRun.ReviewTemplate, "Add review prompt");
        _harness.Commit("harness/projects/sample/review-skill.md", SampleRun.ReviewSkill, "Add sample review skill");
        _harness.Commit("harness/prompts/plan.md", SampleRun.PlanTemplate, "Add plan prompt");
        _harness.Commit("harness/projects/sample/plan-skill.md", SampleRun.PlanSkill, "Add sample plan skill");
        _harness.Commit("harness/prompts/sweep.md", SampleRun.SweepTemplate, "Add sweep prompt");
        _harness.Commit("harness/prompts/triage.md", SampleRun.TriageTemplate, "Add triage prompt");

        using (var seed = new Repository(_seed.Path))
        {
            seed.Network.Push(seed.Network.Remotes.Add("fixture", _remote.Path), "refs/heads/main:refs/heads/main");
        }

        ContentRoot = Path.Combine(_root.Path, "content");
        DataRoot = Path.Combine(_root.Path, "data");
        SecretsFile = Path.Combine(_config.Path, "secrets.env");
        PostgresEnvFile = Path.Combine(_config.Path, "postgres.env");
        TaskPath = Path.Combine(_config.Path, "update-readme-file.md");
        Directory.CreateDirectory(ContentRoot);
        WriteSecrets(ValidSecrets);
        WriteTask(ValidTask);
        WriteOwnerOnly(PostgresEnvFile, "POSTGRES_PASSWORD=test-db-password\n");

        _settings = new JsonObject
        {
            ["Logging"] = new JsonObject { ["LogLevel"] = new JsonObject { ["Default"] = "None" } },
            ["Cade"] = new JsonObject
            {
                ["Agent"] = new JsonObject
                {
                    ["Model"] = "claude-sonnet-5-5",
                    ["Effort"] = "high",
                    ["MaxTurns"] = 30,
                    ["MaxBudgetUsd"] = 2,
                    ["TimeoutSeconds"] = 60,
                },
                ["Review"] = new JsonObject
                {
                    ["Model"] = "claude-sonnet-5-5",
                    ["Effort"] = "high",
                    ["MaxTurns"] = 15,
                    ["MaxBudgetUsd"] = 1,
                    ["TimeoutSeconds"] = 60,
                },
                ["Plan"] = new JsonObject
                {
                    ["Model"] = "claude-opus-5-5",
                    ["Effort"] = "high",
                    ["MaxTurns"] = 40,
                    ["MaxBudgetUsd"] = 3,
                    ["TimeoutSeconds"] = 60,
                },
                ["Sweep"] = new JsonObject
                {
                    ["Model"] = "claude-sonnet-5-5",
                    ["Effort"] = "high",
                    ["MaxTurns"] = 40,
                    ["MaxBudgetUsd"] = 4,
                    ["TimeoutSeconds"] = 60,
                },
                ["Triage"] = new JsonObject
                {
                    ["Model"] = "claude-sonnet-5-5",
                    ["Effort"] = "high",
                    ["MaxTurns"] = 25,
                    ["MaxBudgetUsd"] = 2,
                    ["TimeoutSeconds"] = 60,
                },
                ["Sandbox"] = new JsonObject
                {
                    ["Image"] = TestImages.FakeClaude,
                    ["MemoryBytes"] = 536870912,
                    ["Cpus"] = 1,
                },
                ["Docker"] = new JsonObject
                {
                    ["ProxyUrl"] = "http://cade-proxy:3128",
                    ["ProxyContainer"] = DockerTestEnvironment.ProxyContainer,
                },
                ["Storage"] = new JsonObject
                {
                    [nameof(DataRoot)] = DataRoot,
                    [nameof(SecretsFile)] = SecretsFile,
                    [nameof(PostgresEnvFile)] = PostgresEnvFile,
                },
                ["Postgres"] = new JsonObject { ["ConnectionString"] = UnusedDatabase },
                ["Harness"] = new JsonObject { ["Path"] = Path.Combine(_harness.Path, "harness") },
                ["GitHub"] = new JsonObject
                {
                    ["CloneUrlTemplate"] = "https://github.com/{0}.git",
                    ["ApiBaseUrl"] = "https://api.github.com/",
                },
            },
        };
        SaveSettings();
    }

    public string ContentRoot { get; }

    public string DataRoot { get; }

    public string SecretsFile { get; }

    public string PostgresEnvFile { get; }

    public string TaskPath { get; }

    public string[] ValidArguments => ["enqueue", "--repo", RepositoryName, "--task", TaskPath, "--base", "main"];

    public void UseDatabase(PostgresTestDatabase database)
    {
        ((JsonObject)((JsonObject)_settings["Cade"]!)["Storage"]!).Remove(nameof(PostgresEnvFile));
        Set("Cade:Postgres:ConnectionString", database.ConnectionString);
    }

    public void DeletePromptTemplate() => File.Delete(Path.Combine(_harness.Path, "harness", "prompts", "task.md"));

    public void DeleteHarnessFile(string relativePath) => File.Delete(Path.Combine(_harness.Path, "harness", relativePath));

    public void WriteHarnessFile(string relativePath, string content) =>
        File.WriteAllText(Path.Combine(_harness.Path, "harness", relativePath), content);

    public void Set(string key, JsonNode? value)
    {
        var segments = key.Split(':');
        var node = _settings;
        foreach (var segment in segments[..^1])
        {
            node = node[segment] as JsonObject ?? (JsonObject)(node[segment] = new JsonObject());
        }

        node[segments[^1]] = value;
        SaveSettings();
    }

    public void WriteAppsettings(string content) => File.WriteAllText(AppsettingsPath, content);

    public void WriteContentFile(string name, string content) => File.WriteAllText(Path.Combine(ContentRoot, name), content);

    public void WriteSecrets(string content) => WriteOwnerOnly(SecretsFile, content);

    public void WriteTask(string content) => File.WriteAllText(TaskPath, content);

    public IHost Build(string[] args, CommandOutput output, Action<IServiceCollection>? replace = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = ContentRoot });
        builder.AddCommand(args);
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

        builder.Services.AddSingleton<ISandboxRuntime>(new ScriptedSandboxRuntime("success"));
        builder.Services.AddSingleton<IRepositoryHost>(new FakeRepositoryHost(_remote.Path));
        builder.Services.AddSingleton<ICommitAuthorSource>(
            new FixedCommitAuthor(new CommitAuthor("Owner", "owner@example.invalid")));
        builder.Services.AddSingleton(output);
        replace?.Invoke(builder.Services);
        return builder.Build();
    }

    public async Task<(int ExitCode, string Out, string Error)> RunAsync(
        string[] args, Action<IServiceCollection>? replace = null)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        using var host = Build(args, new CommandOutput(stdout, stderr), replace);

        var exitCode = await host.RunCommandAsync();
        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    public void Dispose()
    {
        _remote.Dispose();
        _seed.Dispose();
        _harness.Dispose();
        _config.Dispose();
        _root.Dispose();
    }

    private static void WriteOwnerOnly(string path, string content)
    {
        File.WriteAllText(path, content);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private string AppsettingsPath => Path.Combine(ContentRoot, "appsettings.json");

    private void SaveSettings() =>
        File.WriteAllText(AppsettingsPath, _settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
}
