using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;

namespace Cade.Application.Ports;

public interface IWorkspaceGit
{
    CommitId? CommitChanges(Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when);

    SecretNeedle? FindSecret(Workspace workspace, CommitId commit, IReadOnlyList<SecretNeedle> needles);

    // InvalidOperationException unless the agent branch in the orchestrator's git directory is at commit. Pushes from
    // that git directory, never from the workspace.
    Task PushBranchAsync(Workspace workspace, CommitId commit, RemoteTarget target, CancellationToken ct);
}
