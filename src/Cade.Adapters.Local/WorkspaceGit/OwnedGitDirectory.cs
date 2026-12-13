using Cade.Adapters.Local.Storage;
using Cade.Domain.Repositories;
using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Adapters.Local.WorkspaceGit;

internal sealed class OwnedGitDirectory : IDisposable
{
    private const string CloneScheme = "file://";
    private const string MirrorName = "mirror";
    private const string IndexFile = "index";

    private OwnedGitDirectory(Repository repository) => Repository = repository;

    public Repository Repository { get; }

    public static void Create(StorageLayout layout, Workspace workspace, string mirrorPath, BranchName baseBranch)
    {
        var path = layout.GitDirFor(workspace.Location);
        if (Directory.Exists(path))
        {
            throw new InvalidOperationException($"Git directory '{path}' already exists.");
        }

        Directory.CreateDirectory(layout.GitDirs);
        Repository.Init(path, isBare: true);
        using var repo = new Repository(path);
        var refspec = $"+refs/heads/{baseBranch.Value}:refs/heads/{baseBranch.Value}";
        repo.Network.Remotes.Add(MirrorName, CloneScheme + mirrorPath, refspec);
        Commands.Fetch(repo, MirrorName, [refspec], null, null);
        repo.Network.Remotes.Remove(MirrorName);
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

    public void Dispose() => Repository.Dispose();
}
