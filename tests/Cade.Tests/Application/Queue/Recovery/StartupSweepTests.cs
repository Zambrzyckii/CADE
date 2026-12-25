using Cade.Adapters.Local.Storage;
using Cade.Adapters.Local.Workspaces;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Queue;
using Cade.Application.Queue.Recovery;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Domain.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application.Queue.Recovery;

[Trait("Category", "Postgres")]
public sealed class StartupSweepTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";

    private readonly TempDir _data = new();
    private readonly StorageLayout _layout;
    private PostgresTestDatabase _database = null!;

    public StartupSweepTests()
    {
        _layout = TestStorage.Under(_data.Path);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync();

    public async ValueTask DisposeAsync()
    {
        _data.Dispose();
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private StartupSweep SweepWith(SpyRuntime runtime) =>
        new(
            runtime,
            new GitWorkspaceStore(_layout),
            new PostgresOutboxStore(_database.DataSource),
            NullLogger<StartupSweep>.Instance);

    private string Workspace(string name) => Path.Combine(_layout.Workspaces, name);

    private string GitDirectory(string name) => Path.Combine(_layout.GitDirs, name + ".git");

    private async Task DeliveringTaskWithPushOf(string workspaceName)
    {
        var queue = new PostgresTaskQueue(_database.DataSource);
        await queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, "sweep", TaskSpec.Parse(TaskId.Parse("sweep"), TaskFile, "sweep"),
                RepositoryId.Parse("test/sample"), BranchName.Parse("main"), 0),
            Ct);
        var claim = await queue.ClaimAsync("w1", TimeSpan.FromSeconds(60), Ct)
            ?? throw new InvalidOperationException("Nothing was claimed.");
        var push = new NewOutboxAction(
            OutboxActionType.PushBranch,
            new PushBranchPayload(
                Repository: RepositoryId.Parse("test/sample"),
                Workspace: WorkspaceLocation.Parse(Workspace(workspaceName)),
                Branch: AgentBranch.Parse("agent/sweep"),
                BaseCommit: CommitId.Parse("0123456789abcdef0123456789abcdef01234567"),
                Commit: CommitId.Parse("89abcdef0123456789abcdef0123456789abcdef"),
                Mode: PushMode.Force));
        var path = new[] { TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Gated, TaskState.Delivering };
        for (var i = 0; i < path.Length - 1; i++)
        {
            await queue.TransitionAsync(claim.Lease, path[i], path[i + 1], null, i + 2 == path.Length ? [push] : [], Ct);
        }
    }

    [Fact]
    public async Task Startup_sweep_removes_orphan_sandboxes()
    {
        var runtime = new SpyRuntime { RemovableSandboxes = 2 };

        var report = await SweepWith(runtime).RunAsync(Ct);

        Assert.Equal(2, report.SandboxesRemoved);
        Assert.Equal([nameof(SpyRuntime.RemoveAllAsync), nameof(SpyRuntime.RemoveAllNetworksAsync)], runtime.Calls);
    }

    [Fact]
    public async Task Startup_sweep_removes_leftover_run_networks()
    {
        var runtime = new SpyRuntime { RemovableNetworks = 3 };

        var report = await SweepWith(runtime).RunAsync(Ct);

        Assert.Equal(3, report.NetworksRemoved);
        Assert.Equal([nameof(SpyRuntime.RemoveAllAsync), nameof(SpyRuntime.RemoveAllNetworksAsync)], runtime.Calls);
    }

    [Fact]
    public async Task Startup_sweep_archives_leftover_workspaces()
    {
        Directory.CreateDirectory(Path.Combine(Workspace("r1"), ".git"));
        File.WriteAllText(Path.Combine(Workspace("r1"), "a.txt"), "left behind");
        File.WriteAllText(Path.Combine(Workspace("r1"), ".git", "HEAD"), "ref: refs/heads/main\n");

        var report = await SweepWith(new SpyRuntime()).RunAsync(Ct);

        Assert.Equal(1, report.WorkspacesArchived);
        Assert.True(File.Exists(Path.Combine(_layout.Archives, "r1.tar")));
        Assert.False(Directory.Exists(Workspace("r1")));
    }

    [Fact]
    public async Task Git_directory_of_a_task_waiting_for_delivery_is_kept()
    {
        await DeliveringTaskWithPushOf("g1");
        Directory.CreateDirectory(GitDirectory("g1"));
        Directory.CreateDirectory(GitDirectory("g2"));

        var report = await SweepWith(new SpyRuntime()).RunAsync(Ct);

        Assert.Equal(1, report.GitDirectoriesRemoved);
        Assert.True(Directory.Exists(GitDirectory("g1")));
        Assert.False(Directory.Exists(GitDirectory("g2")));
    }
}
