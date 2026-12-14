using Cade.Domain.Errors;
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
        CloneInto(mirrorPath, workspacePath, baseBranch.Value, ct);
        using var repo = new Repository(workspacePath);
        repo.Network.Remotes.Remove(OriginName);
        var baseCommit = repo.Head.Tip.Sha;
        var agentBranch = repo.CreateBranch(branch.Value);
        Commands.Checkout(repo, agentBranch);
        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, CommitId.Parse(baseCommit));
    }

    public static Workspace CloneCommit(
        string gitDirectoryPath, string workspacePath, AgentBranch from, AgentBranch branch, CommitId commit, CancellationToken ct)
    {
        CloneInto(gitDirectoryPath, workspacePath, from.Value, ct);
        try
        {
            using var repo = new Repository(workspacePath);
            repo.Network.Remotes.Remove(OriginName);
            if (repo.Head.Tip.Sha != commit.Value)
            {
                throw new InvalidOperationException($"Branch '{from.Value}' is not at commit '{commit.Value}'.");
            }

            Commands.Checkout(repo, repo.Branches[branch.Value] ?? repo.CreateBranch(branch.Value));
        }
        catch
        {
            Directory.Delete(workspacePath, recursive: true);
            throw;
        }

        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, commit);
    }

    // Both refusals are decided on the mirror before anything is cloned, so they leave no folder behind. A LastPushed that the
    // mirror does not know at all is the same refusal as one outside the branch, never a fallback to the base.
    public static Workspace ClonePullRequest(
        string mirrorPath, string workspacePath, AgentBranch branch, CommitId lastPushed, CancellationToken ct)
    {
        string tip;
        using (var mirror = new Repository(mirrorPath))
        {
            var head = mirror.Branches[branch.Value]?.Tip
                ?? throw new InvalidInputException($"The branch {branch.Value} does not exist on the remote.");
            var pushed = mirror.Lookup<Commit>(lastPushed.Value);
            if (pushed is null || mirror.ObjectDatabase.FindMergeBase(pushed, head)?.Sha != pushed.Sha)
            {
                throw new InvalidInputException($"The branch {branch.Value} no longer holds the last pushed commit {lastPushed.Value}.");
            }

            tip = head.Sha;
        }

        CloneInto(mirrorPath, workspacePath, branch.Value, ct);
        try
        {
            using var repo = new Repository(workspacePath);
            repo.Network.Remotes.Remove(OriginName);
            if (repo.Head.Tip.Sha != tip)
            {
                throw new InvalidOperationException($"Branch '{branch.Value}' is not at commit '{tip}' after the clone.");
            }
        }
        catch
        {
            Directory.Delete(workspacePath, recursive: true);
            throw;
        }

        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, CommitId.Parse(tip));
    }

    private static void CloneInto(string sourcePath, string workspacePath, string sourceBranch, CancellationToken ct)
    {
        if (Directory.Exists(workspacePath))
        {
            throw new InvalidOperationException($"Workspace directory '{workspacePath}' already exists.");
        }

        var options = new CloneOptions(new FetchOptions { OnTransferProgress = _ => !ct.IsCancellationRequested })
        {
            BranchName = sourceBranch
        };
        try
        {
            Repository.Clone(CloneScheme + sourcePath, workspacePath, options);
        }
        catch (UserCancelledException) when (ct.IsCancellationRequested)
        {
            ct.ThrowIfCancellationRequested();
            throw;
        }
    }
}
