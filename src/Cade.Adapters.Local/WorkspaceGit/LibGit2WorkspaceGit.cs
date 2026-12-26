using Cade.Adapters.Local.Storage;
using Cade.Application.Delivery;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Ports.Repositories;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.WorkspaceGit;

internal sealed class LibGit2WorkspaceGit(StorageLayout layout) : IWorkspaceGit
{
    public CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when) =>
        GitCall.Run(() =>
        {
            using var owned = OwnedGitDirectory.OpenWithWorkspace(layout, workspace);
            return WorkspaceCommitter.CommitAll(owned, workspace, message, author, when);
        });

    public SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles) =>
        GitCall.Run(() =>
        {
            using var owned = OwnedGitDirectory.OpenBare(layout, workspace);
            return CommitSecretScanner.Find(owned, workspace, commit, needles);
        });

    public Task PushBranchAsync(Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct)
    {
        GitCall.Run(
            () =>
            {
                using var owned = OwnedGitDirectory.OpenBare(layout, workspace);
                BranchPusher.Push(owned, workspace, commit, target, mode, ct);
            },
            ct);
        return Task.CompletedTask;
    }

    public CommitId MergeBase(Workspace workspace, BranchName baseBranch) =>
        GitCall.Run(() =>
        {
            using var owned = OwnedGitDirectory.OpenBare(layout, workspace);
            return CommitComparer.MergeBase(owned, workspace.Branch, baseBranch);
        });

    public bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant) =>
        GitCall.Run(() =>
        {
            using var owned = OwnedGitDirectory.OpenBare(layout, workspace);
            return CommitComparer.IsAncestor(owned, ancestor, descendant);
        });

    public ChangeSet Compare(Workspace workspace, CommitId from, CommitId to) =>
        GitCall.Run(() =>
        {
            using var owned = OwnedGitDirectory.OpenBare(layout, workspace);
            return CommitComparer.Compare(owned, from, to);
        });

    public FileAtCommit ReadFile(Workspace workspace, CommitId commit, string path) =>
        GitCall.Run(() =>
        {
            using var owned = OwnedGitDirectory.OpenBare(layout, workspace);
            return CommitComparer.ReadFile(owned, commit, path);
        });
}
