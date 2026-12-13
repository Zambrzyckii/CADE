using Cade.Application.Ports;
using Cade.Domain.Workspaces;

namespace Cade.Application.Workspaces;

// The mirror fetch inside CreateAsync must not run twice at once for one repository, so CreateAsync holds the
// repository's lock. Every other member passes straight through.
public sealed class MirrorLockedWorkspaceStore(IWorkspaceStore inner, IRepositoryLock locks) : IWorkspaceStore
{
    public async Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct)
    {
        await using var held = await locks.AcquireAsync(request.Repository, ct);
        return await inner.CreateAsync(request, ct);
    }

    public RetainedWorkspace Retain(Workspace workspace) => inner.Retain(workspace);

    public void Discard(Workspace workspace) => inner.Discard(workspace);

    public void Release(Workspace workspace) => inner.Release(workspace);

    public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep) => inner.Sweep(keep);
}
