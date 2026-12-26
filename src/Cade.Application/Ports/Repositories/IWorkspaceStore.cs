using Cade.Application.Queue.Recovery;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports.Repositories;

public interface IWorkspaceStore
{
    Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct);

    // The agent branch of source must be at commit.
    Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct);

    // Never throws for a failed archive, the result reports it.
    ArchiveResult Archive(Workspace workspace);

    // The orchestrator's git directory stays for delivery.
    void DeleteWorkspace(Workspace workspace);

    void DeleteGitDirectory(Workspace workspace);

    /// <summary>
    /// Call it only before any claim, so that nothing on disk belongs to a live attempt.
    /// It never stops at one failure and names each in <see cref="SweepReport.Failures"/>.
    /// </summary>
    SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep);
}
