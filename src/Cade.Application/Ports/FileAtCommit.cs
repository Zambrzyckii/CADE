namespace Cade.Application.Ports;

public abstract record FileAtCommit
{
    // A regular file that git does not count as binary, read as UTF-8.
    public sealed record Text(string Content) : FileAtCommit;

    // Nothing sits at the path, and every folder on the way to it is a folder or absent.
    public sealed record Missing : FileAtCommit;

    // A link, a submodule or a folder sits at the path, or something other than a folder sits where one of its folders
    // should be.
    public sealed record NotRegular : FileAtCommit;

    // A regular file whose content git counts as binary.
    public sealed record Binary : FileAtCommit;
}
