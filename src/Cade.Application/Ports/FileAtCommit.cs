namespace Cade.Application.Ports;

public abstract record FileAtCommit
{
    /// <summary>A regular file that git does not count as binary, read as UTF-8.</summary>
    public sealed record Text(string Content) : FileAtCommit;

    /// <summary>Nothing sits at the path, and every folder on the way to it is a folder or absent.</summary>
    public sealed record Missing : FileAtCommit;

    /// <summary>
    /// A link, a submodule or a folder sits at the path, or something that is no folder sits where the path needs a folder.
    /// </summary>
    public sealed record NotRegular : FileAtCommit;

    /// <summary>A regular file whose content git counts as binary.</summary>
    public sealed record Binary : FileAtCommit;
}
