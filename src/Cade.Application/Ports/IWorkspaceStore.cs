using Cade.Application.Queue;
using Cade.Application.Workspaces;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceStore
{
    // Also creates the orchestrator's git directory for the workspace and fetches the base branch into it.
    // With request.Start, the workspace folder is cloned through file:// from the orchestrator git directory of
    // Start.Source at its agent branch, origin removed, and must be at Start.Commit. The new git directory fetches the
    // base from the mirror as before, then the agent branch from the source git directory, and must hold Start.Commit.
    // The returned Workspace has BaseCommit Start.Commit, so the next commit's parent is Start.Commit.
    // With request.PullRequest, the workspace folder is cloned from the mirror at refs/heads/<agent branch>, after the mirror
    // fetch, origin removed. The new git directory fetches the base and the agent branch from the mirror. The branch tip
    // must contain PullRequest.LastPushed and becomes the BaseCommit of the returned Workspace, so the next commit's parent
    // is the tip. StateChangedException "The branch <branch> does not exist on the remote." when the mirror has no such
    // branch, and "The branch <branch> no longer holds the last pushed commit <sha>." when the tip does not contain it.
    // Neither leaves a folder or a git directory behind. Where git itself reports a missing branch, commit or object,
    // CreateAsync throws StateChangedException too.
    Task<Workspace> CreateAsync(WorkspaceRequest request, CancellationToken ct);

    // Creates workspaces/<run> with the files of commit, cloned through file:// from the orchestrator git directory of
    // source at its agent branch, which must be at commit. The checkout gets no orchestrator git directory of its own.
    // DeleteWorkspace deletes it. It never reads the agent's workspace folder.
    Task<Workspace> CheckOutAsync(Workspace source, CommitId commit, RunId run, CancellationToken ct);

    // Archives the folder into the kept folder and deletes it. Never throws for a failed archive, it reports it.
    ArchiveResult Archive(Workspace workspace);

    // Deletes the folder only. The git directory stays for delivery.
    void DeleteWorkspace(Workspace workspace);

    // Deletes the orchestrator's git directory of the workspace. Idempotent.
    void DeleteGitDirectory(Workspace workspace);

    // Archives every workspace folder on disk and deletes every git directory whose workspace is not in keep.
    // Never stops at one failure. Each folder or git directory that could not be archived or deleted is named in
    // SweepReport.Failures. Runs only before any claim, so nothing on disk belongs to a live attempt.
    SweepReport Sweep(IReadOnlyCollection<WorkspaceLocation> keep);
}
