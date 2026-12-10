using Apss.Worker.Git;
using LibGit2Sharp;

namespace Apss.Worker.Delivery;

public static class WorkspaceCommitter
{
    public static string? CommitAll(Workspace workspace, string message, Signature author)
    {
        using var repo = Workspaces.OpenVerified(workspace);
        var baseCommit = repo.Lookup<Commit>(workspace.BaseCommit)
            ?? throw new InvalidOperationException($"Base commit '{workspace.BaseCommit}' is missing from the workspace.");

        var branchRef = "refs/heads/" + workspace.Branch;
        repo.Refs.Add(branchRef, baseCommit.Id, allowOverwrite: true);
        repo.Refs.Add("HEAD", branchRef, allowOverwrite: true);

        Commands.Stage(repo, "*");
        if (!repo.Diff.Compare<TreeChanges>(baseCommit.Tree, DiffTargets.Index).Any())
        {
            return null;
        }

        return repo.Commit(message, author, author).Sha;
    }
}
