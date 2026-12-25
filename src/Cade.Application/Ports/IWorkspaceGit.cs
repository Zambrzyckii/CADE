using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceGit
{
    CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when);

    SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles);

    /// <summary>
    /// The agent branch in the orchestrator's git directory must be at commit.
    /// Otherwise it throws <see cref="Cade.Domain.Errors.StateChangedException"/>.
    /// </summary>
    Task PushBranchAsync(Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct);

    CommitId MergeBase(Workspace workspace, BranchName baseBranch);

    /// <summary>True also when ancestor is descendant. Both commits must be in the git directory.</summary>
    bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant);

    /// <summary>Both commits must be in the git directory.</summary>
    ChangeSet Compare(Workspace workspace, CommitId from, CommitId to);

    /// <summary>The commit must be in the git directory.</summary>
    FileAtCommit ReadFile(Workspace workspace, CommitId commit, string path);
}
