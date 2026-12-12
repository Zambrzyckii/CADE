using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Workspaces;

internal static class WorkspaceRetention
{
    public const string HiddenGitName = ".git.untrusted";

    public static RetainedWorkspace Retain(Workspace workspace)
    {
        var path = workspace.Location.Value;
        if (!Directory.Exists(path))
        {
            return new RetainedWorkspace(workspace.Location, GitMetadataState.Hidden, null);
        }

        try
        {
            HideAgentGit(path);
            return new RetainedWorkspace(workspace.Location, GitMetadataState.Hidden, null);
        }
        catch (Exception exception)
        {
            return new RetainedWorkspace(workspace.Location, StateAfterFailure(path), exception.Message);
        }
    }

    public static bool HasGitEntry(string workspacePath) =>
        !CanSearch(workspacePath) || EntryExists(Path.Combine(workspacePath, ".git"));

    private static GitMetadataState StateAfterFailure(string path)
    {
        try
        {
            return HasGitEntry(path) ? GitMetadataState.StillPresent : GitMetadataState.Hidden;
        }
        catch (Exception)
        {
            return GitMetadataState.StillPresent;
        }
    }

    private static void HideAgentGit(string workspacePath)
    {
        var root = Path.GetFullPath(workspacePath);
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
}
