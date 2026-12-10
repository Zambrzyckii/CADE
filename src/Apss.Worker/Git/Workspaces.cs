using LibGit2Sharp;

namespace Apss.Worker.Git;

public static class Workspaces
{
    private const string OriginName = "origin";

    public static Workspace Create(string mirrorPath, string workspacesRoot, string taskId, string baseBranch, string runId)
    {
        var path = Path.Combine(workspacesRoot, runId);
        if (Directory.Exists(path))
        {
            throw new InvalidOperationException($"Workspace directory '{path}' already exists.");
        }

        Repository.Clone("file://" + mirrorPath, path, new CloneOptions { BranchName = baseBranch });

        using var repo = new Repository(path);
        repo.Network.Remotes.Remove(OriginName);
        var baseCommit = repo.Head.Tip.Sha;
        var branch = repo.CreateBranch("agent/" + taskId);
        Commands.Checkout(repo, branch);
        return new Workspace(path, branch.FriendlyName, baseCommit, runId, taskId);
    }

    public static void Delete(Workspace workspace)
    {
        if (Directory.Exists(workspace.Path))
        {
            Directory.Delete(workspace.Path, recursive: true);
        }
    }

    public static Repository OpenVerified(Workspace workspace)
    {
        var root = Path.GetFullPath(workspace.Path);
        var gitDirectory = new DirectoryInfo(Path.Combine(root, ".git"));
        if (!gitDirectory.Exists || gitDirectory.LinkTarget is not null)
        {
            throw new InvalidOperationException($"'{gitDirectory.FullName}' is not a real directory.");
        }

        if (File.Exists(Path.Combine(gitDirectory.FullName, "objects", "info", "alternates")))
        {
            throw new InvalidOperationException("The workspace repository declares alternate object stores.");
        }

        var repo = new Repository(root);
        var expectedGitPath = gitDirectory.FullName + Path.DirectorySeparatorChar;
        var expectedWorkingDirectory = root + Path.DirectorySeparatorChar;
        if (repo.Info.Path != expectedGitPath || repo.Info.WorkingDirectory != expectedWorkingDirectory)
        {
            repo.Dispose();
            throw new InvalidOperationException("The workspace repository does not resolve to its own directory.");
        }

        return repo;
    }
}
