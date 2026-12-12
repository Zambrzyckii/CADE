using System.Runtime.Versioning;
using System.Text.Json;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local.Harness;
using Cade.Adapters.Local.Runs;
using Cade.Adapters.Local.Secrets;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.WorkspaceGit;
using Cade.Adapters.Local.Workspaces;
using Cade.Application;
using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Sandbox;
using Cade.Application.Secrets;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using Docker.DotNet;
using LibGit2Sharp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Support;

[SupportedOSPlatform("linux")]
internal sealed class RunScenario : IAsyncDisposable
{
    public const string TaskName = "update-readme-file";
    public const string TaskTitle = "Update the readme file";
    public const string AgentBranchName = "agent/" + TaskName;
    public const string ClaudeToken = "test-claude-token";
    public const string GitHubToken = "test-github-token";

    private const string ValidTask = "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n";
    private const string ValidSecrets = $"CLAUDE_CODE_OAUTH_TOKEN={ClaudeToken}\nCADE_GITHUB_TOKEN={GitHubToken}\n";

    private readonly TempRepo _harnessRepo = TempRepo.Create();
    private readonly TempRepo _seed = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly TempDir _config = new();
    private readonly DockerClient? _docker;
    private readonly StorageLayout _layout;
    private readonly HarnessLayout _harnessLayout;
    private ISandboxRuntime _runtime;
    private string _repository = "test/sample";
    private int _timeoutSeconds = 60;
    private string? _createFailure;
    private string? _hideFailure;
    private string? _deleteFailure;
    private bool _seedPublished;
    private ServiceProvider? _provider;

    private RunScenario(DockerClient? docker)
    {
        _harnessRepo.Commit("harness/projects/sample/CLAUDE.md", "Sample.\n", "Add sample project");
        _harnessRepo.Commit("harness/prompts/task.md", "{{repo}} {{branch}} {{project_instructions}} {{task}}", "Add prompt");
        _harnessLayout = new HarnessLayout(Path.Combine(_harnessRepo.Path, "harness"));

        var secretsFile = Path.Combine(_config.Path, "secrets.env");
        _layout = StorageLayout.Resolve(
            new StorageOptions { DataRoot = _data.Path, SecretsFile = secretsFile }, new Dictionary<string, string?>());
        WithSecrets(ValidSecrets);

        _docker = docker;
        Remote = TempRepo.Create(bare: true);
        Host = new FakeRepositoryHost(Remote.Path);
        if (docker is null)
        {
            Sandbox = new ScriptedSandboxRuntime("success");
            _runtime = Sandbox;
        }
        else
        {
            _runtime = new DockerSandboxRuntime(
                docker,
                Options.Create(new DockerSandboxOptions { Network = DockerTestEnvironment.SandboxNetwork, ProxyUrl = "http://cade-proxy:3128" }));
        }
    }

    public static DateTimeOffset Now { get; } = new(2026, 12, 10, 8, 9, 10, TimeSpan.Zero);

    public FakeRepositoryHost Host { get; }

    public ScriptedSandboxRuntime? Sandbox { get; private set; }

    public TempRepo Remote { get; }

    public RunRecord? SavedRecord { get; private set; }

    public string? SavedRecordLocation { get; private set; }

    public bool RunsIsEmpty => !Directory.Exists(_layout.Runs) || Directory.GetFileSystemEntries(_layout.Runs).Length == 0;

    public static RunScenario InProcess() => new(docker: null);

    public static RunScenario InDocker() => new(new DockerClientBuilder().Build());

    public RunScenario AgentEditsTheReadme() => Script("success");

    public RunScenario AgentChangesNothing() => Script("nochange");

    public RunScenario AgentFails() => Script("fail");

    public RunScenario AgentNeverFinishes(int timeoutSeconds = 1)
    {
        _timeoutSeconds = timeoutSeconds;
        return Script("hang");
    }

    public RunScenario AgentCommitsTheClaudeToken() => Script("leak");

    public RunScenario PullRequestIsAlreadyOpen(Uri url)
    {
        Host.ExistingPullRequest = url;
        return this;
    }

    public RunScenario WorkspaceCannotBeCreated(string message)
    {
        _createFailure = message;
        return this;
    }

    public RunScenario WorkspaceCannotBeHidden(string message)
    {
        _hideFailure = message;
        return this;
    }

    public RunScenario WorkspaceCannotBeDeleted(string message)
    {
        _deleteFailure = message;
        return this;
    }

    public RunScenario WithRuntime(ISandboxRuntime runtime)
    {
        _runtime = runtime;
        Sandbox = runtime as ScriptedSandboxRuntime;
        return this;
    }

    public RunScenario WithSecrets(string content)
    {
        File.WriteAllText(_layout.SecretsFile, content);
        File.SetUnixFileMode(_layout.SecretsFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return this;
    }

    public RunScenario ForRepository(string repository)
    {
        _repository = repository;
        return this;
    }

    public string RunDirectoryOf(ScenarioResult run) => Path.Combine(_layout.Runs, run.Record.RunId);

    public async Task<ScenarioResult> RunTaskAsync(CancellationToken ct = default)
    {
        if (_docker is not null)
        {
            DockerTestEnvironment.Require(TestImages.FakeClaude);
        }

        PublishSeed();
        _provider ??= BuildServices();
        var request = new RunRequest(
            TaskSpec.Parse(TaskId.Parse(TaskName), ValidTask, "scenario task"),
            RepositoryId.Parse(_repository),
            BranchName.Parse("main"));

        var report = await _provider.GetRequiredService<RunService>().RunAsync(request, ct);

        var record = JsonSerializer.Deserialize<RunRecordDocument>(
            File.ReadAllText(report.RecordLocation), RunRecordDocument.JsonOptions)!;
        return new ScenarioResult(
            report.Outcome, report.PullRequest, record, WorkspaceStateOf(record.RunId), RemoteHasAgentBranch());
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }

        _docker?.Dispose();
        Remote.Dispose();
        _seed.Dispose();
        _harnessRepo.Dispose();
        _config.Dispose();
        _data.Dispose();
    }

    private RunScenario Script(string scenario)
    {
        if (_docker is null)
        {
            Sandbox = new ScriptedSandboxRuntime(scenario);
            _runtime = Sandbox;
        }
        else
        {
            _seed.Commit(".cade-fake-script", scenario + "\n", "Add fake script");
        }

        return this;
    }

    private void PublishSeed()
    {
        if (_seedPublished)
        {
            return;
        }

        using var seed = new Repository(_seed.Path);
        seed.Network.Push(seed.Network.Remotes.Add("scenario", Remote.Path), "refs/heads/main:refs/heads/main");
        _seedPublished = true;
    }

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddCadeApplication();
        services.AddSingleton(Options.Create(new AgentOptions
        {
            Model = "claude-sonnet-5-5",
            MaxTurns = 30,
            MaxBudgetUsd = 2m,
            TimeoutSeconds = _timeoutSeconds
        }));
        services.AddSingleton(Options.Create(new SandboxOptions
        {
            Image = TestImages.FakeClaude,
            MemoryBytes = 536870912,
            Cpus = 1
        }));

        services.AddRequiredSecret(ClaudeCodeSecretKeys.OAuthToken).AddRequiredSecret(GitHubSecretKeys.Token);
        services.AddSingleton<ISecretStore>(
            provider => new SecretsFileStore(_layout.SecretsFile, provider.GetServices<RequiredSecret>()));
        services.AddSingleton<IHarness>(new GitHarness(_harnessLayout));
        services.AddSingleton<ICommitAuthorSource>(new FixedCommitAuthor(new CommitAuthor("Owner", "owner@example.invalid")));
        services.AddSingleton<IWorkspaceStore>(
            new FailingWorkspaceStore(new GitWorkspaceStore(_layout), _createFailure, _hideFailure, _deleteFailure));
        services.AddSingleton<IWorkspaceGit>(new GitWorkspaceGit());
        services.AddSingleton<IRunOutputStore>(new FileRunOutputStore(new RunDirectoryLayout(_layout.Runs)));
        services.AddSingleton<IRunRecordStore>(
            new RecordingRunRecordStore(new FileRunRecordStore(new RunDirectoryLayout(_layout.Runs)), this));
        services.AddSingleton<IAgentCli>(new ClaudeCodeCli());
        services.AddSingleton(_runtime);
        services.AddSingleton<IRepositoryHost>(Host);
        return services.BuildServiceProvider();
    }

    private WorkspaceState WorkspaceStateOf(string run)
    {
        var workspace = Path.Combine(_layout.Workspaces, run);
        if (!Directory.Exists(workspace))
        {
            return WorkspaceState.Deleted;
        }

        if (Directory.Exists(Path.Combine(workspace, ".git")))
        {
            return WorkspaceState.KeptWithGitPresent;
        }

        return Directory.Exists(Path.Combine(workspace, WorkspaceRetention.HiddenGitName))
            ? WorkspaceState.KeptWithGitHidden
            : throw new InvalidOperationException($"The kept workspace '{workspace}' has neither .git nor .git.untrusted.");
    }

    private bool RemoteHasAgentBranch()
    {
        using var remote = new Repository(Remote.Path);
        return remote.Branches[AgentBranchName] is not null;
    }

    private sealed class FailingWorkspaceStore(
        IWorkspaceStore inner, string? createFailure, string? hideFailure, string? deleteFailure) : IWorkspaceStore
    {
        public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) =>
            createFailure is null ? inner.CreateAsync(request, ct) : throw new InvalidOperationException(createFailure);

        public RetainedWorkspace Retain(Workspace workspace) =>
            hideFailure is null
                ? inner.Retain(workspace)
                : new RetainedWorkspace(workspace.Location, GitMetadataState.StillPresent, hideFailure);

        public void Discard(Workspace workspace)
        {
            if (deleteFailure is not null)
            {
                throw new IOException(deleteFailure);
            }

            inner.Discard(workspace);
        }
    }

    private sealed class RecordingRunRecordStore(IRunRecordStore inner, RunScenario scenario) : IRunRecordStore
    {
        public async Task<string> SaveAsync(RunRecord record, CancellationToken ct)
        {
            var location = await inner.SaveAsync(record, ct);
            scenario.SavedRecord = record;
            scenario.SavedRecordLocation = location;
            return location;
        }
    }
}
