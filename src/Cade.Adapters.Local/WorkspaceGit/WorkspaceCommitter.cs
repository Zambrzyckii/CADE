using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class WorkspaceCommitter
{
    private const string GitName = ".git";
    private const FileStatus NotStaged = FileStatus.Unaltered | FileStatus.Ignored | FileStatus.Nonexistent;

    public static CommitId? CommitAll(
        OwnedGitDirectory owned, Workspace workspace, TaskTitle message, CommitAuthor author, DateTimeOffset when)
    {
        var repo = owned.Repository;
        var baseCommit = repo.Lookup<Commit>(workspace.BaseCommit.Value)
            ?? throw new InvalidOperationException(
                $"Base commit '{workspace.BaseCommit.Value}' is missing from the git directory.");

        repo.Index.Replace(baseCommit.Tree);
        StageWorkspaceChanges(repo, Path.GetFullPath(workspace.Location.Value));
        RejectGitEntries(repo.Index);

        var tree = repo.ObjectDatabase.CreateTree(repo.Index);
        if (tree.Sha == baseCommit.Tree.Sha)
        {
            return null;
        }

        var signature = new Signature(author.Name, author.Email, when);
        var commit = repo.ObjectDatabase.CreateCommit(
            signature, signature, message.Value, tree, [baseCommit], prettifyMessage: true);
        repo.Refs.Add("refs/heads/" + workspace.Branch.Value, commit.Id, allowOverwrite: true);
        return CommitId.Parse(commit.Sha);
    }

    private static void StageWorkspaceChanges(Repository repo, string root)
    {
        var options = new StatusOptions
        {
            Show = StatusShowOption.WorkDirOnly,
            IncludeUntracked = true,
            RecurseUntrackedDirs = true,
            IncludeIgnored = false,
            DetectRenamesInWorkDir = false,
        };
        foreach (var entry in repo.RetrieveStatus(options))
        {
            if ((entry.State & ~NotStaged) == 0 || IsLeftOut(root, entry.FilePath))
            {
                continue;
            }

            if (entry.State.HasFlag(FileStatus.DeletedFromWorkdir))
            {
                repo.Index.Remove(entry.FilePath);
            }
            else
            {
                repo.Index.Add(entry.FilePath);
            }
        }
    }

    private static bool IsLeftOut(string root, string path)
    {
        if (path.EndsWith('/'))
        {
            return true;
        }

        var segments = path.Split('/');
        if (segments.Any(IsGitName))
        {
            return true;
        }

        var directory = root;
        foreach (var segment in segments[..^1])
        {
            directory = Path.Combine(directory, segment);
            if (FileSystemEntries.Exists(Path.Combine(directory, GitName)))
            {
                return true;
            }
        }

        return false;
    }

    private static void RejectGitEntries(LibGit2Sharp.Index index)
    {
        foreach (var entry in index)
        {
            if (entry.Mode == Mode.GitLink || entry.Path.Split('/').Any(IsGitName))
            {
                throw new InvalidOperationException($"The index holds the git entry '{entry.Path}', so no commit is made.");
            }
        }
    }

    private static bool IsGitName(string segment) => string.Equals(segment, GitName, StringComparison.OrdinalIgnoreCase);
}
