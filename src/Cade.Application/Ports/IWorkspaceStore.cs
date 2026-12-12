using Cade.Application.Workspaces;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceStore
{
    Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct);

    RetainedWorkspace Retain(Workspace workspace);

    void Discard(Workspace workspace);
}
