using Cade.Domain.Workspaces;
using Cade.Worker.Git;
using LibGit2Sharp;

namespace Cade.Worker.Delivery;

public static class WorkspaceCommitter
{
    public static string? CommitAll(Workspace workspace, string message, Signature author)
    {
        using var repo = Workspaces.OpenVerified(workspace);
        var baseCommit = repo.Lookup<Commit>(workspace.BaseCommit.Value)
            ?? throw new InvalidOperationException($"Base commit '{workspace.BaseCommit.Value}' is missing from the workspace.");

        var branchRef = "refs/heads/" + workspace.Branch.Value;
        repo.Refs.Add(branchRef, baseCommit.Id, allowOverwrite: true);
        repo.Refs.Add("HEAD", branchRef, allowOverwrite: true);

        Commands.Stage(repo, "*");
        var tree = repo.ObjectDatabase.CreateTree(repo.Index);
        if (tree.Sha == baseCommit.Tree.Sha)
        {
            return null;
        }

        var commit = repo.ObjectDatabase.CreateCommit(author, author, message, tree, [baseCommit], prettifyMessage: true);
        repo.Refs.Add(branchRef, commit.Id, allowOverwrite: true);
        return commit.Sha;
    }
}
