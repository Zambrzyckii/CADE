using Cade.Application.Delivery;
using Cade.Application.Outbox.PullRequests;
using Cade.Application.Ports.Repositories;
using Cade.Application.Verification.Changes;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Tests.Application.Tasks.FailingPorts;

internal sealed class NotAncestorGit(IWorkspaceGit inner) : IWorkspaceGit
{
    public CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when) =>
        inner.CommitChanges(workspace, message, author, when);

    public SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles) =>
        inner.FindSecret(workspace, commit, needles);

    public Task PushBranchAsync(
        Workspace workspace, CommitId commit, RemoteTarget target, PushMode mode, CancellationToken ct) =>
        inner.PushBranchAsync(workspace, commit, target, mode, ct);

    public CommitId MergeBase(Workspace workspace, BranchName baseBranch) => inner.MergeBase(workspace, baseBranch);

    public bool IsAncestor(Workspace workspace, CommitId ancestor, CommitId descendant) => false;

    public ChangeSet Compare(Workspace workspace, CommitId from, CommitId to) => inner.Compare(workspace, from, to);

    public FileAtCommit ReadFile(Workspace workspace, CommitId commit, string path) =>
        inner.ReadFile(workspace, commit, path);
}
