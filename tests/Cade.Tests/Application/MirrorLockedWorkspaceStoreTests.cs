using Cade.Application.Delivery;
using Cade.Application.Ports;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Application;

public sealed class MirrorLockedWorkspaceStoreTests
{
    private static readonly RepositoryId Repository = RepositoryId.Parse("test/sample");

    private static readonly Workspace Sample = new(
        WorkspaceLocation.Parse("/data/workspaces/sample"),
        AgentBranch.Parse("agent/sample-task"),
        CommitId.Parse("0123456789abcdef0123456789abcdef01234567"));

    private static WorkspaceRequest Request() => new(
        RunId.For(TaskId.Parse("sample-task"), DateTimeOffset.UnixEpoch),
        Repository,
        RemoteUrl.Parse("https://example.test/test/sample.git"),
        BranchName.Parse("main"),
        AgentBranch.Parse("agent/sample-task"));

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
        var store = new MirrorLockedWorkspaceStore(new RecordingStore(events, failure: new IOException("fetch failed")), new RecordingLock(events));

        var error = await Assert.ThrowsAsync<IOException>(() => store.CreateAsync(Request(), TestContext.Current.CancellationToken));

        Assert.Equal("fetch failed", error.Message);
        Assert.Equal(["acquire test/sample", "create", "release"], events);
    }

    [Fact]
    public void Retain_and_discard_pass_through_without_the_lock()
    {
        var events = new List<string>();
        var store = new MirrorLockedWorkspaceStore(new RecordingStore(events), new RecordingLock(events));

        var retained = store.Retain(Sample);
        store.Discard(Sample);

        Assert.Equal(Sample.Location, retained.Location);
        Assert.Equal(["retain", "discard"], events);
    }

    private sealed class RecordingStore(List<string> events, Exception? failure = null) : IWorkspaceStore
    {
        public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct)
        {
            events.Add("create");
            return failure is null ? Task.FromResult(Sample) : Task.FromException<Workspace>(failure);
        }

        public RetainedWorkspace Retain(Workspace workspace)
        {
            events.Add("retain");
            return new RetainedWorkspace(workspace.Location, GitMetadataState.Hidden, null);
        }

        public void Discard(Workspace workspace) => events.Add("discard");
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
