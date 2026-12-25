using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

/// <summary>Where git itself reports a missing branch, commit or object, a member throws StateChangedException.</summary>
public interface IWorkspaceGit
{
    CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when);

    SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles);

    /// <summary>
    /// Throws StateChangedException unless the agent branch in the orchestrator's git directory is at commit.
    /// Pushes from that git directory, never from the workspace folder.
    /// With PushMode.FastForward it never moves the remote branch to a commit that does not contain its current one.
    /// Every refusal of the remote, in either mode, is a PushRejectedException.
    /// </summary>
    Task PushBranchAsync(Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct);

    /// <summary>
    /// The merge base of the agent branch and baseBranch in the orchestrator's git directory of the workspace.
    /// Throws StateChangedException when there is none, and when either branch is missing from the git directory.
    /// </summary>
    CommitId MergeBase(Workspace workspace, BranchName baseBranch);

    /// <summary>True also when ancestor is descendant. Both commits must be in the git directory.</summary>
    bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant);

    /// <summary>
    /// Reads only the orchestrator's git directory, so rename detection never depends on a config the agent wrote.
    /// Both commits must be in the git directory.
    /// </summary>
    ChangeSet Compare(Workspace workspace, CommitId from, CommitId to);

    /// <summary>The commit must be in the git directory.</summary>
    FileAtCommit ReadFile(Workspace workspace, CommitId commit, string path);
}
