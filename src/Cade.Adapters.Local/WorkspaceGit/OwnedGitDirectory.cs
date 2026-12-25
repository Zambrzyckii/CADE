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
    private const string HeadsPrefix = "refs/heads/";

    private OwnedGitDirectory(Repository repository) => Repository = repository;

    public Repository Repository { get; }

    /// <summary>The agent branch of a continued workspace is fetched from GitDirectory, where its name is Branch.</summary>
    public sealed record BranchSource(string GitDirectory, AgentBranch Branch);

    public static void Create(
        StorageLayout layout, Workspace workspace, string mirrorPath, BranchName baseBranch, BranchSource? agentBranch)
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
        if (agentBranch is not null)
        {
            FetchFrom(
                repo, agentBranch.GitDirectory, $"+refs/heads/{agentBranch.Branch.Value}:refs/heads/{workspace.Branch.Value}");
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
        var fetched = repo.Refs.Where(reference => reference.CanonicalName.StartsWith(HeadsPrefix, StringComparison.Ordinal))
            .ToDictionary(reference => reference.CanonicalName, reference => reference.TargetIdentifier);
        repo.Network.Remotes.Remove(SourceName);
        foreach (var (name, target) in fetched.Where(entry => repo.Refs[entry.Key] is null))
        {
            repo.Refs.Add(name, target);
        }
    }

    public void Dispose() => Repository.Dispose();
}
