using Cade.Application.Delivery;
using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.WorkspaceGit;

internal sealed class GitWorkspaceGit : IWorkspaceGit
{
    public CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when)
    {
        using var verified = VerifiedWorkspaceRepository.Open(workspace);
        return WorkspaceCommitter.CommitAll(verified, workspace, message, author, when);
    }

    public SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles)
    {
        using var verified = VerifiedWorkspaceRepository.Open(workspace);
        return CommitSecretScanner.Find(verified, workspace, commit, needles);
    }

    public Task PushBranchAsync(Workspace workspace, RemoteTarget target, CancellationToken ct)
    {
        using var verified = VerifiedWorkspaceRepository.Open(workspace);
        BranchPusher.Push(verified, workspace, target, ct);
        return Task.CompletedTask;
    }
}
