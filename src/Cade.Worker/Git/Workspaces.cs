using Cade.Domain.Repositories;
using LibGit2Sharp;

namespace Cade.Worker.Git;

public static class Workspaces
{
    public const string HiddenGitName = ".git.untrusted";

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
        var branch = repo.CreateBranch(AgentBranch.Prefix + taskId);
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

    public static void HideAgentGit(Workspace workspace)
    {
        var root = Path.GetFullPath(workspace.Path);
        var source = new FileInfo(Path.Combine(root, ".git"));
        var target = new FileInfo(Path.Combine(root, HiddenGitName));
        AllowOwnerAccess(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        if (!EntryExists(source.FullName))
        {
            return;
        }

        if (EntryExists(target.FullName))
        {
            if (target.LinkTarget is null && Directory.Exists(target.FullName))
            {
                AllowOwnerAccessRecursively(new DirectoryInfo(target.FullName));
                Directory.Delete(target.FullName, recursive: true);
            }
            else
            {
                target.Delete();
            }
        }

        if (Directory.Exists(source.FullName))
        {
            Directory.Move(source.FullName, target.FullName);
        }
        else
        {
            File.Move(source.FullName, target.FullName);
        }
    }

    public static bool HasGitEntry(string workspacePath) =>
        !CanSearch(workspacePath) || EntryExists(Path.Combine(workspacePath, ".git"));

    public static Repository OpenVerified(Workspace workspace)
    {
        var root = Path.GetFullPath(workspace.Path);
        var gitDirectory = new DirectoryInfo(Path.Combine(root, ".git"));
        if (!gitDirectory.Exists || gitDirectory.LinkTarget is not null)
        {
            throw new InvalidOperationException($"'{gitDirectory.FullName}' is not a real directory.");
        }

        if (EntryExists(Path.Combine(gitDirectory.FullName, "objects", "info", "alternates")))
        {
            throw new InvalidOperationException("The workspace repository declares alternate object stores.");
        }

        if (EntryExists(Path.Combine(gitDirectory.FullName, "commondir")))
        {
            throw new InvalidOperationException("The workspace repository names a common directory.");
        }

        if (FindSymbolicLink(gitDirectory) is { } link)
        {
            throw new InvalidOperationException($"'{link.FullName}' is a symbolic link inside the workspace's .git.");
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

    private static bool CanSearch(string directory) =>
        OperatingSystem.IsWindows() || (File.GetUnixFileMode(directory) & UnixFileMode.UserExecute) != 0;

    private static void AllowOwnerAccess(string directory, UnixFileMode required)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var mode = File.GetUnixFileMode(directory);
        if ((mode & required) != required)
        {
            File.SetUnixFileMode(directory, mode | required);
        }
    }

    private static void AllowOwnerAccessRecursively(DirectoryInfo directory)
    {
        AllowOwnerAccess(directory.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        foreach (var child in directory.EnumerateDirectories())
        {
            if (child.LinkTarget is null)
            {
                AllowOwnerAccessRecursively(child);
            }
        }
    }

    private static bool EntryExists(string path) =>
        File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static FileSystemInfo? FindSymbolicLink(DirectoryInfo directory)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null)
            {
                return entry;
            }

            if (entry is DirectoryInfo child && FindSymbolicLink(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
