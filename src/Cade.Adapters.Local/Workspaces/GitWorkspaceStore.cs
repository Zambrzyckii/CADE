using Cade.Adapters.Local.Storage;
using Cade.Application.Ports;
using Cade.Application.Workspaces;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Workspaces;

internal sealed class GitWorkspaceStore(StorageLayout layout) : IWorkspaceStore
{
    public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) =>
        Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var mirror = new RepositoryMirror(layout).EnsureUpToDate(request.Remote, request.Repository, ct);
            ct.ThrowIfCancellationRequested();
            return WorkspaceCloner.Clone(mirror, layout.WorkspaceFor(request.Run), request.Base, request.Branch, ct);
        });

    public RetainedWorkspace Retain(Workspace workspace) => WorkspaceRetention.Retain(workspace);

    public void Discard(Workspace workspace)
    {
        var path = workspace.Location.Value;
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
