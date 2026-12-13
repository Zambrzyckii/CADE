using Cade.Application.Delivery;
using Cade.Application.Verification;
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

    // Reads only the orchestrator's git directory. Rename detection never depends on a config the agent wrote.
    // InvalidOperationException when either commit is missing.
    ChangeSet Compare(Workspace workspace, CommitId from, CommitId to);

    // The UTF-8 text of path at commit, or null when the commit has no such file or the entry is not a regular file.
    // InvalidInputException for a binary blob, InvalidOperationException when the commit is missing.
    string? ReadFile(Workspace workspace, CommitId commit, string path);
}
