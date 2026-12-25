using System.Globalization;
using System.Runtime.Versioning;
using Cade.Adapters.ClaudeCode;
using Cade.Adapters.Docker;
using Cade.Adapters.GitHub;
using Cade.Adapters.Local;
using Cade.Adapters.Local.Runs;
using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.Workspaces;
using Cade.Application;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Queue.Recovery;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Fix;
using Cade.Application.Runs.Kinds.Implement;
using Cade.Application.Runs.Kinds.Review;
using Cade.Application.Workspaces;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Cade.Tests.Support.RunScenarios;

[SupportedOSPlatform("linux")]
internal sealed class RunScenario : IAsyncDisposable
{
    public const string TaskName = "update-readme-file";
    public const string TaskTitle = "Update the readme file";
    public const string AgentBranchName = "agent/" + TaskName;
    public const string ClaudeToken = "test-claude-token";
    public const string GitHubToken = "test-github-token";

    public const string ValidTask =
        "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";
    private const string ValidSecrets = $"CLAUDE_CODE_OAUTH_TOKEN={ClaudeToken}\nCADE_GITHUB_TOKEN={GitHubToken}\n";

    private readonly TempRepo _harnessRepo = TempRepo.Create();
    private readonly TempRepo _seed = TempRepo.Create();
    private readonly TempDir _data = new();
    private readonly TempDir _config = new();
    private readonly bool _inDocker;
    private readonly StorageLayout _layout;
    private ISandboxRuntime? _runtime;
    private string _repository = "test/sample";
    private int _timeoutSeconds = 60;
    private string? _createFailure;
    private string? _archiveFailure;
    private string? _releaseFailure;
    private string? _deleteFailure;
    private bool _cancelAfterCreate;
    private string? _identityFailure;
    private CancellationTokenSource? _runCancellation;
    private bool _seedPublished;
    private Action<IServiceCollection>? _configureServices;
    private IRunEvents? _runEvents;
    private ServiceProvider? _provider;

    private RunScenario(bool inDocker)
    {
        _harnessRepo.Commit("harness/projects/sample/CLAUDE.md", "Sample.\n", "Add sample project");
        _harnessRepo.Commit(
            "harness/projects.json",
            """{ "projects": [ { "repository": "test/sample", "project": "sample" }, { "repository": "test/other", "project": "other" } ] }""",
            "Add router");
        _harnessRepo.Commit("harness/projects/sample/policy.json", """{ "defaultCategory": "change" }""", "Add sample policy");
        _harnessRepo.Commit("harness/projects/sample/verifiers.json", SampleRun.VerifiersJson, "Add sample verifiers");
        _harnessRepo.Commit("harness/prompts/task.md", SampleRun.TaskTemplate, "Add prompt");
        _harnessRepo.Commit("harness/prompts/fix.md", SampleRun.FixTemplate, "Add fix prompt");
        _harnessRepo.Commit("harness/prompts/continue.md", SampleRun.ContinueTemplate, "Add continue prompt");
        _harnessRepo.Commit("harness/prompts/review.md", SampleRun.ReviewTemplate, "Add review prompt");
        _harnessRepo.Commit("harness/projects/sample/review-skill.md", SampleRun.ReviewSkill, "Add sample review skill");
        _harnessRepo.Commit("harness/prompts/plan.md", SampleRun.PlanTemplate, "Add plan prompt");
        _harnessRepo.Commit("harness/projects/sample/plan-skill.md", SampleRun.PlanSkill, "Add sample plan skill");
        _harnessRepo.Commit("harness/prompts/sweep.md", SampleRun.SweepTemplate, "Add sweep prompt");
        _harnessRepo.Commit("harness/prompts/triage.md", SampleRun.TriageTemplate, "Add triage prompt");

        _seed.Commit("tests/a.test", "Assert.True(x)\n", "Add sample test");

        if (inDocker)
        {
            CommitCadeCheck();
        }

        var secretsFile = Path.Combine(_config.Path, "secrets.env");
        _layout = StorageLayout.Resolve(
            new StorageOptions
            {
                DataRoot = _data.Path,
                SecretsFile = secretsFile,
                PostgresEnvFile = Path.Combine(_config.Path, "postgres.env"),
            },
            new Dictionary<string, string?>());
        WithSecrets(ValidSecrets);

        _inDocker = inDocker;
        Remote = TempRepo.Create(bare: true);
        Host = new FakeRepositoryHost(Remote.Path);
        if (!inDocker)
        {
            Sandbox = new ScriptedSandboxRuntime("success");
            _runtime = Sandbox;
        }
    }

    public static DateTimeOffset Now { get; } = new(2026, 12, 10, 8, 9, 10, TimeSpan.Zero);

    public FakeRepositoryHost Host { get; }

    public ScriptedSandboxRuntime? Sandbox { get; private set; }

    public TempRepo Remote { get; }

    public RunRecord? SavedRecord { get; private set; }

    public string? SavedRecordLocation { get; private set; }

    public bool GitDirectoriesAreEmpty =>
        !Directory.Exists(_layout.GitDirs) || Directory.GetFileSystemEntries(_layout.GitDirs).Length == 0;

    public bool RunsIsEmpty => !Directory.Exists(_layout.Runs) || Directory.GetFileSystemEntries(_layout.Runs).Length == 0;

    public IServiceProvider Services
    {
        get
        {
            if (_inDocker)
            {
                DockerTestEnvironment.Require(TestImages.FakeClaude);
            }

            PublishSeed();
            return _provider ??= BuildServices();
        }
    }

    public static RunScenario InProcess() => new(inDocker: false);

    public static RunScenario InDocker() => new(inDocker: true);

    public RunScenario AgentEditsTheReadme() => Script("success");

    public RunScenario AgentChangesNothing() => Script("nochange");

    public RunScenario AgentChangesThePackageLock() => Script("lock-change");

    public RunScenario AgentBreaksThePackageLock() => Script("lock-broken");

    public RunScenario AgentChangesTheLockAndAddsALargeMigration() => Script("lock-and-big-migration");

    public RunScenario WithSeedFile(string path, string content)
    {
        _seed.Commit(path, content, "Add seed file");
        return this;
    }

    public RunScenario AgentWorksSlowly() => Script("slow");

    public RunScenario AgentFails() => Script("fail");

    public RunScenario AgentNeverFinishes(int timeoutSeconds = 1)
    {
        _timeoutSeconds = timeoutSeconds;
        return Script("hang");
    }

    public RunScenario AgentCommitsTheClaudeToken() => Script("leak");

    public RunScenario WorkspaceCannotBeCreated(string message)
    {
        _createFailure = message;
        return this;
    }

    public RunScenario WorkspaceCannotBeArchived(string message)
    {
        _archiveFailure = message;
        return this;
    }

    public RunScenario GitDirectoryCannotBeDeleted(string message)
    {
        _releaseFailure = message;
        return this;
    }

    public RunScenario WorkspaceCannotBeDeleted(string message)
    {
        _deleteFailure = message;
        return this;
    }

    public RunScenario CancelledAfterTheWorkspaceIsCreated()
    {
        _cancelAfterCreate = true;
        return this;
    }

    public RunScenario GitIdentityIsMissing(string message)
    {
        _identityFailure = message;
        return this;
    }

    public RunScenario WithRuntime(ISandboxRuntime runtime)
    {
        _runtime = runtime;
        Sandbox = runtime as ScriptedSandboxRuntime;
        return this;
    }

    public RunScenario WithRunEvents(IRunEvents events)
    {
        _runEvents = events;
        return this;
    }

    public RunScenario ConfigureServices(Action<IServiceCollection> configure)
    {
        _configureServices = configure;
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

    public RunScenario WithVerifiers(string json) => WithHarnessFile("projects/sample/verifiers.json", json);

    public RunScenario WithHarnessFile(string relativePath, string content)
    {
        _harnessRepo.Commit("harness/" + relativePath, content, "Change harness file");
        return this;
    }

    public string RunDirectoryOf(ScenarioResult run) => RunDirectoryOf(run.Record.RunId);

    public string RunDirectoryOf(string run) => Path.Combine(_layout.Runs, run);

    public string GitDirectoryOf(string run) => _layout.GitDirFor(WorkspaceLocation.Parse(Path.Combine(_layout.Workspaces, run)));

    public WorkspaceState WorkspaceStateOf(string run)
    {
        if (Directory.Exists(Path.Combine(_layout.Workspaces, run)))
        {
            return WorkspaceState.StillOnDisk;
        }

        return File.Exists(Path.Combine(_layout.Archives, run + ".tar")) ? WorkspaceState.Archived : WorkspaceState.Deleted;
    }

    public Task<ScenarioResult> RunTaskAsync(CancellationToken ct = default) => RunAsync(TaskRequest(), ct);

    public RunRequest FixRequest(ScenarioResult head, string failure, string? handoff, int sequence = 1)
    {
        var (spec, repository, baseBranch, lease) = TaskRequest();
        return new FixRequest(
            Spec: spec,
            Repository: repository,
            BaseBranch: baseBranch,
            Lease: lease,
            Fix: new FixInput(
                Source: head.Report.Workspace ?? throw new InvalidOperationException("The run left no workspace."),
                Commit: head.Report.Commit ?? throw new InvalidOperationException("The run made no commit."),
                Failure: failure,
                Handoff: handoff),
            Round: sequence);
    }

    public RunRequest ReviewRequest(CommitId commit, string diff, string? handoff, int sequence = 1)
    {
        var (spec, repository, baseBranch, lease) = TaskRequest();
        return new ReviewRequest(
            Spec: spec,
            Repository: repository,
            BaseBranch: baseBranch,
            Lease: lease,
            Review: new ReviewInput(Commit: commit, Diff: diff, Handoff: handoff),
            Round: sequence);
    }

    public async Task<ScenarioResult> RunAsync(RunRequest request, CancellationToken ct = default)
    {
        var provider = Services;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _runCancellation = cancellation;
        var ran = await provider.GetRequiredService<RunService>().RunAsync(request, cancellation.Token);
        var report = ran is RunServiceResult.Finished finished
            ? finished.Report
            : throw new InvalidOperationException("The prompt was over the limit, so no run started.");

        var record = RunRecordDocument.Parse(File.ReadAllText(
            report.Save is SaveResult.Saved saved
                ? saved.Location
                : throw new InvalidOperationException("The run record was not saved.")));
        return new ScenarioResult(report.Outcome, record, WorkspaceStateOf(record.RunId), RemoteHasAgentBranch(), report);
    }

    public async ValueTask DisposeAsync()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }

        Remote.Dispose();
        _seed.Dispose();
        _harnessRepo.Dispose();
        _config.Dispose();
        _data.Dispose();
    }

    private ImplementRequest TaskRequest() => new(
        TaskSpec.Parse(TaskId.Parse(TaskName), ValidTask, "scenario task"),
        RepositoryId.Parse(_repository),
        BranchName.Parse("main"),
        SampleRun.Lease());

    private RunScenario Script(string scenario)
    {
        if (!_inDocker)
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

    private void CommitCadeCheck()
    {
        var script = Path.Combine(_harnessRepo.Path, "harness", "bin", "cade-check");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        File.Copy(Path.Combine(RepositoryRoot.Path, "harness", "bin", "cade-check"), script);
        _harnessRepo.Commit("harness/bin/cade-check", File.ReadAllText(script), "Add cade-check");
    }

    private ServiceProvider BuildServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Agent:Model"] = "claude-sonnet-5-5",
                ["Cade:Agent:Effort"] = "high",
                ["Cade:Agent:MaxTurns"] = "30",
                ["Cade:Agent:MaxBudgetUsd"] = "2",
                ["Cade:Agent:TimeoutSeconds"] = _timeoutSeconds.ToString(CultureInfo.InvariantCulture),
                ["Cade:Review:Model"] = "claude-sonnet-5-5",
                ["Cade:Review:Effort"] = "high",
                ["Cade:Review:MaxTurns"] = "15",
                ["Cade:Review:MaxBudgetUsd"] = "1",
                ["Cade:Review:TimeoutSeconds"] = "600",
                ["Cade:Plan:Model"] = "claude-opus-5-5",
                ["Cade:Plan:Effort"] = "high",
                ["Cade:Plan:MaxTurns"] = "40",
                ["Cade:Plan:MaxBudgetUsd"] = "3",
                ["Cade:Plan:TimeoutSeconds"] = "1800",
                ["Cade:Sweep:Model"] = "claude-sonnet-5-5",
                ["Cade:Sweep:Effort"] = "high",
                ["Cade:Sweep:MaxTurns"] = "40",
                ["Cade:Sweep:MaxBudgetUsd"] = "4",
                ["Cade:Sweep:TimeoutSeconds"] = "1800",
                ["Cade:Triage:Model"] = "claude-sonnet-5-5",
                ["Cade:Triage:Effort"] = "high",
                ["Cade:Triage:MaxTurns"] = "25",
                ["Cade:Triage:MaxBudgetUsd"] = "2",
                ["Cade:Triage:TimeoutSeconds"] = "1200",
                ["Cade:Sandbox:Image"] = TestImages.FakeClaude,
                ["Cade:Sandbox:MemoryBytes"] = "536870912",
                ["Cade:Sandbox:Cpus"] = "1",
                ["Cade:Docker:ProxyUrl"] = "http://cade-proxy:3128",
                ["Cade:Docker:ProxyContainer"] = DockerTestEnvironment.ProxyContainer,
                ["Cade:Storage:DataRoot"] = _layout.DataRoot,
                ["Cade:Storage:SecretsFile"] = _layout.SecretsFile,
                ["Cade:Harness:Path"] = Path.Combine(_harnessRepo.Path, "harness"),
                ["Cade:GitHub:CloneUrlTemplate"] = "https://github.com/{0}.git",
                ["Cade:GitHub:ApiBaseUrl"] = "https://api.github.com/",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services
            .AddCadeApplication(configuration)
            .AddClaudeCodeAgent()
            .AddDockerSandbox(configuration)
            .AddFileStorage(configuration)
            .AddGitWorkspaces()
            .AddGitHarness(configuration)
            .AddGitHubDelivery(configuration);

        services.AddSingleton<ICommitAuthorSource>(
            _identityFailure is null
                ? new FixedCommitAuthor(new CommitAuthor("Owner", "owner@example.invalid"))
                : new MissingCommitAuthor(_identityFailure));
        services.AddSingleton<IWorkspaceStore>(provider => new FailingWorkspaceStore(
            ActivatorUtilities.CreateInstance<GitWorkspaceStore>(provider),
            _createFailure,
            _archiveFailure,
            _deleteFailure,
            _releaseFailure,
            _cancelAfterCreate ? () => _runCancellation!.Cancel() : null));
        services.AddSingleton<IRunRecordStore>(
            provider => new RecordingRunRecordStore(ActivatorUtilities.CreateInstance<FileRunRecordStore>(provider), this));
        if (_runtime is not null)
        {
            services.AddSingleton(_runtime);
        }

        services.AddSingleton<IRepositoryHost>(Host);
        if (_runEvents is not null)
        {
            services.AddSingleton(_runEvents);
        }

        _configureServices?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private bool RemoteHasAgentBranch()
    {
        using var remote = new Repository(Remote.Path);
        return remote.Branches[AgentBranchName] is not null;
    }

    private sealed class MissingCommitAuthor(string message) : ICommitAuthorSource
    {
        public CommitAuthor Read() => throw new InvalidInputException(message);
    }

    private sealed class FailingWorkspaceStore(
        IWorkspaceStore inner, string? createFailure, string? archiveFailure, string? deleteFailure, string? releaseFailure,
        Action? afterCreate)
        : IWorkspaceStore
    {
        public async Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct)
        {
            if (createFailure is not null)
            {
                throw new InvalidOperationException(createFailure);
            }

            var workspace = await inner.CreateAsync(request, ct);
            afterCreate?.Invoke();
            return workspace;
        }

        public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct) =>
            inner.CheckOutAsync(source, commit, run, ct);

        public ArchiveResult Archive(Workspace workspace) =>
            archiveFailure is null
                ? inner.Archive(workspace)
                : new ArchiveResult.NotArchived(workspace.Location, archiveFailure);

        public void DeleteWorkspace(Workspace workspace)
        {
            if (deleteFailure is not null)
            {
                throw new IOException(deleteFailure);
            }

            inner.DeleteWorkspace(workspace);
        }

        public void DeleteGitDirectory(Workspace workspace)
        {
            if (releaseFailure is not null)
            {
                throw new IOException(releaseFailure);
            }

            inner.DeleteGitDirectory(workspace);
        }

        public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep) => inner.Sweep(keep);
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
