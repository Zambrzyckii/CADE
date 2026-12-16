using Cade.Application.Delivery;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceGit
{
    CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when);

    SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles);

    // InvalidOperationException unless the agent branch in the orchestrator's git directory is at commit. Pushes from
    // that git directory, never from the workspace. With fastForwardOnly the push never moves the remote branch to a commit
    // that does not contain the remote's current one, and a refusal is a PushRejectedException.
    Task PushBranchAsync(Workspace workspace, CommitId commit, RemoteTarget target, bool fastForwardOnly, CancellationToken ct);

    // The merge base of the agent branch and refs/heads/<baseBranch> in the orchestrator git directory of workspace.
    // InvalidOperationException "The branch <branch> has no merge base with <base>." when none exists.
    CommitId MergeBase(Workspace workspace, BranchName baseBranch);

    // True when ancestor is descendant or lies in its history. InvalidOperationException when either commit is missing.
    bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant);

    // Reads only the orchestrator's git directory. Rename detection never depends on a config the agent wrote.
    // InvalidOperationException when either commit is missing.
    ChangeSet Compare(Workspace workspace, CommitId from, CommitId to);

    // The UTF-8 text of path at commit, or null when the commit has no such file or the entry is not a regular file.
    // InvalidInputException for a binary blob, InvalidOperationException when the commit is missing.
    string? ReadFile(Workspace workspace, CommitId commit, string path);
}
