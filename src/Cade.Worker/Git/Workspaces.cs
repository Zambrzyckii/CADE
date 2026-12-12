using Cade.Domain.Workspaces;
using LibGit2Sharp;

namespace Cade.Worker.Git;

public static class Workspaces
{
    public static Repository OpenVerified(Workspace workspace)
    {
        var root = Path.GetFullPath(workspace.Location.Value);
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
