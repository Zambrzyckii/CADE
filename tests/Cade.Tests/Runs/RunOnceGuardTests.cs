using System.Runtime.Versioning;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Harness;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application.Ports;
using Cade.Application.Sandbox;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Worker.Config;
using Cade.Worker.Runs;

namespace Cade.Tests.Runs;

[SupportedOSPlatform("linux")]
internal sealed class RunOnceFixture : IDisposable
{
    public const string TaskId = "update-readme-file";
    public const string TaskTitle = "Update the readme file";
    public const string ClaudeToken = "test-claude-token";
    public const string GitHubToken = "test-github-token";

    private const string ValidTask = "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n";
    private const string ValidSecrets = $"CLAUDE_CODE_OAUTH_TOKEN={ClaudeToken}\nCADE_GITHUB_TOKEN={GitHubToken}\n";

    private readonly TempRepo _harnessRepo = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly TempDir _config = new();

    public RunOnceFixture(ISandboxRuntime runtime, string cloneUrlTemplate = "", string secrets = ValidSecrets)
    {
        _harnessRepo.Commit("harness/projects/sample/CLAUDE.md", "Sample.\n", "Add sample project");
        _harnessRepo.Commit("harness/prompts/task.md", "{{repo}} {{branch}} {{project_instructions}} {{task}}", "Add prompt");

        var secretsFile = Path.Combine(_config.Path, "secrets.env");
        File.WriteAllText(secretsFile, secrets);
        File.SetUnixFileMode(secretsFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        TaskFilePath = Path.Combine(_config.Path, TaskId + ".md");
        File.WriteAllText(TaskFilePath, ValidTask);

        var options = new CadeOptions
        {
            Image = TestImages.FakeClaude,
            Network = DockerTestEnvironment.SandboxNetwork,
            ProxyUrl = "http://cade-proxy:3128",
            Model = "claude-sonnet-5-5",
            MaxTurns = 30,
            MaxBudgetUsd = 2m,
            MemoryBytes = 536870912,
            Cpus = 1,
            TimeoutSeconds = 60,
            HarnessPath = Path.Combine(_harnessRepo.Path, "harness"),
            CloneUrlTemplate = cloneUrlTemplate
        };
        Layout = StorageLayout.Resolve(
            new StorageOptions { DataRoot = _data.Path, SecretsFile = secretsFile }, new Dictionary<string, string?>());
        Subject = new RunOnce(new RunOnceContext(
            options,
            Layout,
            new GitHarness(new HarnessLayout(new HarnessOptions { Path = options.HarnessPath }.ResolvePath(Directory.GetCurrentDirectory()))),
            new GitWorkspaceStore(Layout),
            new GitWorkspaceGit(),
            new SecretsFileStore(secretsFile, [new(ClaudeCodeSecretKeys.OAuthToken), new(GitHubSecretKeys.Token)]),
            runtime,
            token =>
            {
                OpenerTokens.Add(token);
                return Opener;
            },
            new FixedCommitAuthor(new CommitAuthor("Owner", "owner@example.invalid")),
            new FixedClock(Now)));
    }

    public static DateTimeOffset Now { get; } = new(2026, 12, 10, 8, 9, 10, TimeSpan.Zero);

    public RunOnce Subject { get; }

    public StorageLayout Layout { get; }

    public RecordingOpener Opener { get; } = new();

    public List<string> OpenerTokens { get; } = [];

    public string TaskFilePath { get; }

    public RunOnceRequest Request(string repo = "test/sample") => new(repo, TaskFilePath, "main");

    public void WriteTask(string content) => File.WriteAllText(TaskFilePath, content);

    public string RunDirectory(RunRecord record) => Path.Combine(Layout.Runs, record.RunId);

    public bool RunsIsEmpty() => !Directory.Exists(Layout.Runs) || Directory.GetFileSystemEntries(Layout.Runs).Length == 0;

    public void Dispose()
    {
        _config.Dispose();
        _data.Dispose();
        _harnessRepo.Dispose();
    }
}

[SupportedOSPlatform("linux")]
public sealed class RunOnceGuardTests : IDisposable
{
    private readonly SpyRuntime _runtime = new();

    private RunOnceFixture? _fixture;

    public void Dispose() => _fixture?.Dispose();

    [Fact]
    public async Task Invalid_secrets_fail_before_any_container_starts()
    {
        _fixture = new RunOnceFixture(_runtime, secrets: "CLAUDE_CODE_OAUTH_TOKEN=test-claude-token\n");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => _fixture.Subject.ExecuteAsync(_fixture.Request(), CancellationToken.None));

        Assert.Contains("CADE_GITHUB_TOKEN", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(_fixture.RunsIsEmpty());
    }

    [Fact]
    public async Task Invalid_task_title_fails_before_any_container_starts()
    {
        _fixture = new RunOnceFixture(_runtime);
        _fixture.WriteTask("# Update\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n");

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => _fixture.Subject.ExecuteAsync(_fixture.Request(), CancellationToken.None));

        Assert.Contains("title", error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(_fixture.RunsIsEmpty());
    }

    [Fact]
    public async Task Invalid_repository_fails_before_any_container_starts()
    {
        _fixture = new RunOnceFixture(_runtime);

        await Assert.ThrowsAsync<InvalidInputException>(
            () => _fixture.Subject.ExecuteAsync(_fixture.Request("test/sample\n"), CancellationToken.None));

        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(_fixture.RunsIsEmpty());
    }

    [Fact]
    public async Task Missing_project_harness_fails_before_any_container_starts()
    {
        _fixture = new RunOnceFixture(_runtime);

        var error = await Assert.ThrowsAsync<InvalidInputException>(
            () => _fixture.Subject.ExecuteAsync(_fixture.Request("test/other"), CancellationToken.None));

        Assert.Contains(Path.Combine("projects", "other", "CLAUDE.md"), error.Message);
        Assert.Equal(0, _runtime.StartCalls);
        Assert.True(_fixture.RunsIsEmpty());
    }
}
