using Cade.Application.Ports.Repositories;
using Cade.Application.Queue.Recovery;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Support.RunScenarios;

internal sealed class FailingWorkspaceStore(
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
