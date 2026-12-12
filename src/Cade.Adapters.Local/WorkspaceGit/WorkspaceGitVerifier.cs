using Cade.Domain.Errors;

namespace Cade.Adapters.Local.WorkspaceGit;

internal static class WorkspaceGitVerifier
{
    public static void Verify(string workspaceRoot)
    {
        var gitDirectory = new DirectoryInfo(Path.Combine(Path.GetFullPath(workspaceRoot), ".git"));
        if (!gitDirectory.Exists || gitDirectory.LinkTarget is not null)
        {
            throw new UntrustedWorkspaceException($"'{gitDirectory.FullName}' is not a real directory.");
        }

        if (FileSystemEntries.Exists(Path.Combine(gitDirectory.FullName, "objects", "info", "alternates")))
        {
            throw new UntrustedWorkspaceException("The workspace repository declares alternate object stores.");
        }

        if (FileSystemEntries.Exists(Path.Combine(gitDirectory.FullName, "commondir")))
        {
            throw new UntrustedWorkspaceException("The workspace repository names a common directory.");
        }

        if (FindSymbolicLink(gitDirectory) is { } link)
        {
            throw new UntrustedWorkspaceException($"'{link.FullName}' is a symbolic link inside the workspace's .git.");
        }
    }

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
