using Cade.Application.Queue;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceStore
{
    /// <summary>
    /// Also creates the orchestrator's git directory of the workspace and fetches the base branch into it.
    /// The workspace folder has no remote.
    /// With WorkspaceOrigin.FromWorkspace the folder holds the agent branch of Source, which must be at Commit.
    /// The returned Workspace then has BaseCommit Commit, so the parent of the next commit is Commit.
    /// With WorkspaceOrigin.FromBranch the folder holds the agent branch of the remote, whose tip must contain LastPushed.
    /// The tip then becomes the BaseCommit of the returned Workspace, so the parent of the next commit is the tip.
    /// Throws StateChangedException when the remote has no such branch and when its tip does not contain LastPushed.
    /// Neither leaves a folder or a git directory behind.
    /// Throws StateChangedException too where git itself reports a missing branch, commit or object.
    /// </summary>
    Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct);

    /// <summary>
    /// A folder for the run with the files of commit, taken from the orchestrator's git directory of source.
    /// The agent branch of source must be at commit.
    /// It never reads the workspace folder of the agent.
    /// The checkout gets no git directory of its own, so <see cref="DeleteWorkspace"/> removes all of it.
    /// </summary>
    Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct);

    /// <summary>
    /// Archives the folder into the kept folder and deletes it. Never throws for a failed archive, the result reports it.
    /// </summary>
    ArchiveResult Archive(Workspace workspace);

    /// <summary>Deletes the folder only. The orchestrator's git directory stays for delivery.</summary>
    void DeleteWorkspace(Workspace workspace);

    /// <summary>Safe to repeat.</summary>
    void DeleteGitDirectory(Workspace workspace);

    /// <summary>
    /// Archives every workspace folder on disk and deletes every git directory whose workspace is not in keep.
    /// Never stops at one failure, and names each folder or git directory it could not handle in SweepReport.Failures.
    /// Call it only before any claim, so that nothing on disk belongs to a live attempt.
    /// </summary>
    SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep);
}
