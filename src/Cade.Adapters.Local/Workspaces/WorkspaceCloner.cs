using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.Workspaces;

internal static class WorkspaceCloner
{
    private const string CloneScheme = "file://";
    private const string OriginName = "origin";

    public static Workspace Clone(string mirrorPath, string workspacePath, BranchName baseBranch, AgentBranch branch, CancellationToken ct)
    {
        if (Directory.Exists(workspacePath))
        {
            throw new InvalidOperationException($"Workspace directory '{workspacePath}' already exists.");
        }

        var options = new CloneOptions(new FetchOptions { OnTransferProgress = _ => !ct.IsCancellationRequested })
        {
            BranchName = baseBranch.Value
        };
        try
        {
            Repository.Clone(CloneScheme + mirrorPath, workspacePath, options);
        }
        catch (UserCancelledException) when (ct.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw;
        }

        using var repo = new Repository(workspacePath);
        repo.Network.Remotes.Remove(OriginName);
        var baseCommit = repo.Head.Tip.Sha;
        var agentBranch = repo.CreateBranch(branch.Value);
        Commands.Checkout(repo, agentBranch);
        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, CommitId.Parse(baseCommit));
    }
}
