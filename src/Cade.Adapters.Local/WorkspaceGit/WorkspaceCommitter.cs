using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class WorkspaceCommitter
{
    public static CommitId? CommitAll(
        VerifiedWorkspaceRepository verified, Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when)
    {
        var repo = verified.Repository;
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

        var signature = new Signature(author.Name, author.Email, when);
        var commit = repo.ObjectDatabase.CreateCommit(signature, signature, message.Value, tree, [baseCommit], prettifyMessage: true);
        repo.Refs.Add(branchRef, commit.Id, allowOverwrite: true);
        return CommitId.Parse(commit.Sha);
    }
}
