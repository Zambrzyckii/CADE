using Cade.Adapters.Local.Storage;
using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal sealed class OwnedGitDirectory : IDisposable
{
    private const string CloneScheme = "file://";
    private const string SourceName = "source";
    private const string IndexFile = "index";

    private OwnedGitDirectory(Repository repository) => Repository = repository;

    public Repository Repository { get; }

    public static void Create(
        StorageLayout layout, Workspace workspace, string mirrorPath, BranchName baseBranch, Workspace? continuedFrom = null)
    {
        var path = layout.GitDirFor(workspace.Location);
        if (Directory.Exists(path))
        {
            throw new InvalidOperationException($"Git directory '{path}' already exists.");
        }

        Directory.CreateDirectory(layout.GitDirs);
        Repository.Init(path, isBare: true);
        using var repo = new Repository(path);
        FetchFrom(repo, mirrorPath, $"+refs/heads/{baseBranch.Value}:refs/heads/{baseBranch.Value}");
        if (continuedFrom is not null)
        {
            FetchFrom(
                repo,
                layout.GitDirFor(continuedFrom.Location),
                $"+refs/heads/{continuedFrom.Branch.Value}:refs/heads/{workspace.Branch.Value}");
        }

        if (repo.Lookup<Commit>(workspace.BaseCommit.Value) is null)
        {
            throw new InvalidOperationException(
                $"Base commit '{workspace.BaseCommit.Value}' is missing from the git directory of the workspace.");
        }
    }

    public static OwnedGitDirectory OpenWithWorkspace(StorageLayout layout, Workspace workspace)
    {
        var path = layout.GitDirFor(workspace.Location);
        var options = new RepositoryOptions
        {
            WorkingDirectoryPath = Path.GetFullPath(workspace.Location.Value),
            IndexPath = Path.Combine(path, IndexFile)
        };
        return new OwnedGitDirectory(new Repository(path, options));
    }

    public static OwnedGitDirectory OpenBare(StorageLayout layout, Workspace workspace) =>
        new(new Repository(layout.GitDirFor(workspace.Location)));

    private static void FetchFrom(Repository repo, string sourcePath, string refspec)
    {
        repo.Network.Remotes.Add(SourceName, CloneScheme + sourcePath, refspec);
        Commands.Fetch(repo, SourceName, [refspec], null, null);
        repo.Network.Remotes.Remove(SourceName);
    }

    public void Dispose() => Repository.Dispose();
}
