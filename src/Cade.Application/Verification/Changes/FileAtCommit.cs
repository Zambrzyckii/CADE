namespace Cade.Application.Verification.Changes;

public abstract record FileAtCommit
{
    public sealed record Text(string Content) : FileAtCommit;

    public sealed record Missing : FileAtCommit;

    /// <summary>
    /// A link, a submodule or a folder sits at the path, or something that is no folder sits where the path needs a folder.
    /// </summary>
    public sealed record NotRegular : FileAtCommit;

    public sealed record Binary : FileAtCommit;
}
