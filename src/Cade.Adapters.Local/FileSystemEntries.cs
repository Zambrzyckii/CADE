namespace Cade.Adapters.Local;

internal static class FileSystemEntries
{
    public static bool Exists(string path) =>
        File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;
}
