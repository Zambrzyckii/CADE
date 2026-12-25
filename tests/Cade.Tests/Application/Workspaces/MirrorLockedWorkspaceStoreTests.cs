using Cade.Application.Delivery;
using Cade.Application.Ports.Repositories;
using Cade.Application.Queue.Recovery;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Application.Workspaces;

public sealed class MirrorLockedWorkspaceStoreTests
{
    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private static readonly SweepReport Swept = new(1, 2, []);

    private static readonly Workspace Sample = new(
        WorkspaceLocation.Parse("/data/workspaces/sample"),
        AgentBranch.Parse("agent/sample-task"),
        CommitId.Parse("0123456789abcdef0123456789abcdef01234567"));

    private static WorkspaceRequest Request() => new(
        Run: RunId.For(TaskId.Parse("sample-task"), DateTimeOffset.UnixEpoch),
        Repository: Repository,
        CloneUrl: RemoteUrl.Parse("https://example.test/test/sample.git"),
        BaseBranch: BranchName.Parse("main"),
        Branch: AgentBranch.Parse("agent/sample-task"),
        Origin: new WorkspaceOrigin.FromBase());

    [Fact]
    public async Task Create_runs_inside_the_lock()
    {
        var events = new List<string>();
        var store = new MirrorLockedWorkspaceStore(new RecordingStore(events), new RecordingLock(events));

        var workspace = await store.CreateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(Sample, workspace);
        Assert.Equal(["acquire test/sample", "create", "release"], events);
    }

    [Fact]
    public async Task Lock_is_released_when_create_throws()
    {
        var events = new List<string>();
        var store = new MirrorLockedWorkspaceStore(
            new RecordingStore(events, failure: new IOException("fetch failed")), new RecordingLock(events));

        var error = await Assert.ThrowsAsync<IOException>(
            () => store.CreateAsync(Request(), TestContext.Current.CancellationToken));

        Assert.Equal("fetch failed", error.Message);
        Assert.Equal(["acquire test/sample", "create", "release"], events);
    }

    [Fact]
    public void Retain_and_discard_pass_through_without_the_lock()
    {
        var events = new List<string>();
        var store = new MirrorLockedWorkspaceStore(new RecordingStore(events), new RecordingLock(events));

        var archiveResult = store.Archive(Sample);
        store.DeleteWorkspace(Sample);
        store.DeleteGitDirectory(Sample);
        var report = store.Sweep([Sample.Location]);

        Assert.Equal(Sample.Location, archiveResult.Workspace);
        Assert.Same(Swept, report);
        Assert.Equal(["retain", "discard", "release git directory", "sweep"], events);
    }

    [Fact]
    public async Task Checkout_passes_through_without_the_lock()
    {
        var events = new List<string>();
        var store = new MirrorLockedWorkspaceStore(new RecordingStore(events), new RecordingLock(events));

        var checkout = await store.CheckOutAsync(Sample, Sample.BaseCommit, Request().Run, TestContext.Current.CancellationToken);

        Assert.Equal(Sample, checkout);
        Assert.Equal(["checkout"], events);
    }

    private sealed class RecordingStore(List<string> events, Exception? failure = null) : IWorkspaceStore
    {
        public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct)
        {
            events.Add("create");
            return failure is null ? Task.FromResult(Sample) : Task.FromException<Workspace>(failure);
        }

        public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct)
        {
            events.Add("checkout");
            return Task.FromResult(Sample);
        }

        public ArchiveResult Archive(Workspace workspace)
        {
            events.Add("retain");
            return new ArchiveResult.Archived(workspace.Location, "/kept/sample.tar");
        }

        public void DeleteWorkspace(Workspace workspace) => events.Add("discard");

        public void DeleteGitDirectory(Workspace workspace) => events.Add("release git directory");

        public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep)
        {
            events.Add("sweep");
            return Swept;
        }
    }

    private sealed class RecordingLock(List<string> events) : IRepositoryLock
    {
        public Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct)
        {
            events.Add($"acquire {repository}");
            return Task.FromResult<IAsyncDisposable>(new Handle(events));
        }

        private sealed class Handle(List<string> events) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                events.Add("release");
                return ValueTask.CompletedTask;
            }
        }
    }
}
