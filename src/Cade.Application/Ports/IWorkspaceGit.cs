using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

// Where git itself reports a missing branch, commit or object, a member throws StateChangedException.
public interface IWorkspaceGit
{
    CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when);

    SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles);

    // StateChangedException unless the agent branch in the orchestrator's git directory is at commit. Pushes from that
    // git directory, never from the workspace. With PushMode.FastForward the push never moves the remote branch to a commit
    // that does not contain the remote's current one. Every refusal, in either mode, is a PushRejectedException.
    Task PushBranchAsync(Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct);

    // The merge base of the agent branch and refs/heads/<baseBranch> in the orchestrator git directory of workspace.
    // StateChangedException "The branch <branch> has no merge base with <base>." when none exists, and when either
    // branch is missing from the git directory.
    CommitId MergeBase(Workspace workspace, BranchName baseBranch);

    // True when ancestor is descendant or lies in its history. Both commits must be in the git directory.
    bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant);

    // Reads only the orchestrator's git directory. Rename detection never depends on a config the agent wrote.
    // Both commits must be in the git directory.
    ChangeSet Compare(Workspace workspace, CommitId from, CommitId to);

    // The UTF-8 text of path at commit, or null when the commit has no such file or the entry is not a regular file.
    // InvalidInputException for a binary blob. The commit must be in the git directory.
    string? ReadFile(Workspace workspace, CommitId commit, string path);
}
