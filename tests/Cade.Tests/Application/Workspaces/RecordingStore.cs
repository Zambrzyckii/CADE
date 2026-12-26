using Cade.Application.Ports.Repositories;
using Cade.Application.Queue.Recovery;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;
using static Cade.Tests.Application.Workspaces.MirrorLockedWorkspaceStoreTests;

namespace Cade.Tests.Application.Workspaces;

internal sealed class RecordingStore(List<string> events, Exception? failure = null) : IWorkspaceStore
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
