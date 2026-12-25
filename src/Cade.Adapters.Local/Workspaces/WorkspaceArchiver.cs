using System.Formats.Tar;
using System.Runtime.Versioning;
using Cade.Adapters.Local.Storage;
using Cade.Domain.Workspaces;

namespace Cade.Adapters.Local.Workspaces;

internal static class WorkspaceArchiver
{
    private const string PartialSuffix = ".partial";
    private const UnixFileMode OwnerAccess = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    public static ArchiveResult Archive(StorageLayout layout, WorkspaceLocation workspace) =>
        Archive(layout, workspace, stream => stream);

    internal static ArchiveResult Archive(StorageLayout layout, WorkspaceLocation workspace, Func<Stream, Stream> wrap)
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
            Directory.CreateDirectory(layout.Archives);
            AllowOwnerAccess(new DirectoryInfo(folder));
            WriteAtomically(folder, archive, wrap);
            Directory.Delete(folder, recursive: true);
            return new ArchiveResult.Archived(workspace, archive);
        }
        catch (Exception exception)
        {
            return new ArchiveResult.NotArchived(workspace, exception.Message);
        }
    }

    private static void WriteAtomically(string folder, string archive, Func<Stream, Stream> wrap)
    {
        var partial = archive + PartialSuffix;
        try
        {
            using (var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var stream = wrap(file))
            using (var writer = new TarWriter(stream, TarEntryFormat.Pax))
            {
                AddChildren(writer, stream, new DirectoryInfo(folder), "");
            }

            File.Move(partial, archive, overwrite: true);
        }
        catch
        {
            File.Delete(partial);
            throw;
        }
    }

    /// <summary>
    /// The catch leaves out an entry that the tar writer refused before its first byte, which is how it refuses a Unix socket.
    /// A FIFO or a device is stored as a header entry and not refused.
    /// An error after any byte was written is rethrown, so the archive fails and is never a damaged tar.
    /// </summary>
    private static void AddChildren(TarWriter writer, Stream stream, DirectoryInfo directory, string prefix)
    {
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            var name = prefix + entry.Name;
            var isFolder = entry is DirectoryInfo && entry.LinkTarget is null;
            var before = stream.Position;
            try
            {
                writer.WriteEntry(entry.FullName, name);
            }
            catch (IOException) when (!isFolder && entry.LinkTarget is null && stream.Position == before)
            {
                continue;
            }

            if (isFolder)
            {
                AddChildren(writer, stream, (DirectoryInfo)entry, name + "/");
            }
        }
    }

    private static void AllowOwnerAccess(DirectoryInfo directory)
    {
        if (!StorageLayout.HasUnixFileModes)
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
