using System.Formats.Tar;
using System.Runtime.Versioning;
using Cade.Adapters.Local.Storage;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Workspaces;

internal static class WorkspaceArchive
{
    private const string PartialSuffix = ".partial";
    private const UnixFileMode OwnerAccess = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static RetainedWorkspace Retain(StorageLayout layout, WorkspaceLocation workspace)
    {
        try
        {
            var archive = layout.ArchiveFor(workspace);
            var folder = Path.GetFullPath(workspace.Value);
            if (!Directory.Exists(folder))
            {
                throw new DirectoryNotFoundException($"'{folder}' does not exist.");
            }

            layout.EnsureDataRoot();
            Directory.CreateDirectory(layout.Kept);
            AllowOwnerAccess(new DirectoryInfo(folder));
            WriteAtomically(folder, archive);
            Directory.Delete(folder, recursive: true);
            return new RetainedWorkspace(workspace, archive, null);
        }
        catch (Exception exception)
        {
            return new RetainedWorkspace(workspace, null, exception.Message);
        }
    }

    private static void WriteAtomically(string folder, string archive)
    {
        var partial = archive + PartialSuffix;
        try
        {
            using (var stream = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new TarWriter(stream, TarEntryFormat.Pax))
            {
                AddChildren(writer, new DirectoryInfo(folder), "");
            }

            File.Move(partial, archive, overwrite: true);
        }
        catch
        {
            File.Delete(partial);
            throw;
        }
    }

    private static void AddChildren(TarWriter writer, DirectoryInfo directory, string prefix)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            var name = prefix + entry.Name;
            var isFolder = entry is DirectoryInfo && entry.LinkTarget is null;
            try
            {
                writer.WriteEntry(entry.FullName, name);
            }
            catch (IOException) when (!isFolder && entry.LinkTarget is null)
            {
                // The tar writer refuses a file type it cannot store, such as a Unix socket. It refuses before it
                // writes a byte, so the entry is left out and the rest of the archive stays intact.
                continue;
            }

            if (isFolder)
            {
                AddChildren(writer, (DirectoryInfo)entry, name + "/");
            }
        }
    }

    private static void AllowOwnerAccess(DirectoryInfo directory)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Allow(directory.FullName, OwnerAccess);
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget is not null)
            {
                continue;
            }

            if (entry is DirectoryInfo child)
            {
                AllowOwnerAccess(child);
            }
            else
            {
                Allow(entry.FullName, UnixFileMode.UserRead);
            }
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static void Allow(string path, UnixFileMode required)
    {
        var mode = File.GetUnixFileMode(path);
        if ((mode & required) != required)
        {
            File.SetUnixFileMode(path, mode | required);
        }
    }
}
