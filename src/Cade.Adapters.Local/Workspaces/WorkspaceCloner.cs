using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.Workspaces;

internal static class WorkspaceCloner
{
    private const string CloneScheme = "file://";
    private const string OriginName = "origin";

    public static Workspace Clone(
        string mirrorPath, string workspacePath, BranchName baseBranch, AgentBranch branch, CancellationToken ct)
    {
        var baseCommit = CloneVerified(
            sourcePath: mirrorPath,
            workspacePath: workspacePath,
            sourceBranch: baseBranch.Value,
            settle: repo => StartAgentBranch(repo, branch),
            ct: ct);
        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, baseCommit);
    }

    public static Workspace CloneCommit(
        string gitDirectoryPath, string workspacePath, AgentBranch from, AgentBranch branch, CommitId commit,
        CancellationToken ct)
    {
        var baseCommit = CloneVerified(
            sourcePath: gitDirectoryPath,
            workspacePath: workspacePath,
            sourceBranch: from.Value,
            settle: repo => CheckOutAtCommit(repo: repo, from: from, branch: branch, commit: commit),
            ct: ct);
        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, baseCommit);
    }

    /// <summary>
    /// Both refusals of <see cref="TipHoldingLastPushed"/> are decided on the mirror before the clone and leave no folder behind.
    /// </summary>
    public static Workspace ClonePullRequest(
        string mirrorPath, string workspacePath, AgentBranch branch, CommitId lastPushed, CancellationToken ct)
    {
        var tip = TipHoldingLastPushed(mirrorPath, branch, lastPushed);
        var baseCommit = CloneVerified(
            sourcePath: mirrorPath,
            workspacePath: workspacePath,
            sourceBranch: branch.Value,
            settle: repo => RequireTip(repo, branch, tip),
            ct: ct);
        return new Workspace(WorkspaceLocation.Parse(workspacePath), branch, baseCommit);
    }

    /// <summary>
    /// <see cref="CloneInto"/> runs outside the try, so that a folder it refuses, which this call did not make, is never deleted.
    /// The origin remote is removed, because its URL is a path on the host, which means nothing inside the sandbox.
    /// </summary>
    private static CommitId CloneVerified(
        string sourcePath, string workspacePath, string sourceBranch, Func<Repository, CommitId> settle, CancellationToken ct)
    {
        CloneInto(sourcePath: sourcePath, workspacePath: workspacePath, sourceBranch: sourceBranch, ct: ct);
        try
        {
            using var repo = new Repository(workspacePath);
            repo.Network.Remotes.Remove(OriginName);
            return settle(repo);
        }
        catch
        {
            Directory.Delete(workspacePath, recursive: true);
            throw;
        }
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
        Repository.Clone(CloneScheme + sourcePath, workspacePath, options);
    }

    private static CommitId StartAgentBranch(Repository repo, AgentBranch branch)
    {
        var baseCommit = repo.Head.Tip.Sha;
        var agentBranch = repo.CreateBranch(branch.Value);
        Commands.Checkout(repo, agentBranch);
        return CommitId.Parse(baseCommit);
    }

    private static CommitId CheckOutAtCommit(Repository repo, AgentBranch from, AgentBranch branch, CommitId commit)
    {
        if (repo.Head.Tip.Sha != commit.Value)
        {
            throw new InvalidOperationException($"Branch '{from.Value}' is not at commit '{commit.Value}'.");
        }

        Commands.Checkout(repo, repo.Branches[branch.Value] ?? repo.CreateBranch(branch.Value));
        return commit;
    }

    /// <summary>
    /// A commit that the mirror does not know at all is refused like one outside the branch, and never falls back to the base.
    /// </summary>
    private static CommitId TipHoldingLastPushed(string mirrorPath, AgentBranch branch, CommitId lastPushed)
    {
        using var mirror = new Repository(mirrorPath);
        var head = mirror.Branches[branch.Value]?.Tip
            ?? throw new StateChangedException($"The branch {branch.Value} does not exist on the remote.");
        var pushed = mirror.Lookup<Commit>(lastPushed.Value);
        if (pushed is null || mirror.ObjectDatabase.FindMergeBase(pushed, head)?.Sha != pushed.Sha)
        {
            throw new StateChangedException(
                $"The branch {branch.Value} no longer holds the last pushed commit {lastPushed.Value}.");
        }

        return CommitId.Parse(head.Sha);
    }

    private static CommitId RequireTip(Repository repo, AgentBranch branch, CommitId tip)
    {
        if (repo.Head.Tip.Sha != tip.Value)
        {
            throw new InvalidOperationException($"Branch '{branch.Value}' is not at commit '{tip.Value}' after the clone.");
        }

        return tip;
    }
}
