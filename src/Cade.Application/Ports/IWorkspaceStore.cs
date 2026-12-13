using Cade.Application.Workspaces;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceStore
{
    // Also creates the orchestrator's git directory for the workspace and fetches the base branch into it.
    Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct);

    // Archives the folder into the kept folder and deletes it. Never throws for a failed archive, it reports it.
    RetainedWorkspace Retain(Workspace workspace);

    // Deletes the folder only. The git directory stays for delivery.
    void Discard(Workspace workspace);

    // Deletes the orchestrator's git directory of the workspace. Idempotent.
    void Release(Workspace workspace);

    // Archives every workspace folder on disk and deletes every git directory whose workspace is not in keep.
    // Never stops at one failure. Each folder or git directory that could not be archived or deleted is named in
    // SweepReport.Failures. Runs only before any claim, so nothing on disk belongs to a live attempt.
    SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep);
}
