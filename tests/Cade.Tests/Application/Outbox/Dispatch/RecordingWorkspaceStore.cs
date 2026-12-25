using Cade.Application.Ports.Repositories;
using Cade.Application.Queue.Recovery;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Application.Outbox.Dispatch;

internal sealed class RecordingWorkspaceStore : IWorkspaceStore
{
    private readonly List<Workspace> _released = [];

    public IReadOnlyList<Workspace> Released => _released;

    public void DeleteGitDirectory(Workspace workspace) => _released.Add(workspace);

    public Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct) => throw new NotSupportedException();

    public Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct) =>
        throw new NotSupportedException();

    public ArchiveResult Archive(Workspace workspace) => throw new NotSupportedException();

    public void DeleteWorkspace(Workspace workspace) => throw new NotSupportedException();

    public SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep) => throw new NotSupportedException();
}
