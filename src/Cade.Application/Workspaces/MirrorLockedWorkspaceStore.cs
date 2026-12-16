using Cade.Application.Ports;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

// The mirror fetch inside CreateAsync must not run twice at once for one repository, so CreateAsync holds the
// repository's lock. Every other member passes straight through, CheckOutAsync included, because it never touches the
// mirror.
public sealed class MirrorLockedWorkspaceStore(IWorkspaceStore inner, IRepositoryLock locks) : IWorkspaceStore
{
    public async Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct)
    {
        await using var held = await locks.AcquireAsync(request.Repository, ct);
        return await inner.CreateAsync(request, ct);
    }

    public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct) =>
        inner.CheckOutAsync(source, commit, run, ct);

    public ArchiveResult Archive(Workspace workspace) => inner.Archive(workspace);

    public void DeleteWorkspace(Workspace workspace) => inner.DeleteWorkspace(workspace);

    public void DeleteGitDirectory(Workspace workspace) => inner.DeleteGitDirectory(workspace);

    public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep) => inner.Sweep(keep);
}
