namespace Cade.Application.Verification.Changes;

public abstract record FileAtCommit
{
    public sealed record Text(string Content) : FileAtCommit;

    public sealed record Missing : FileAtCommit;

    // A link, a submodule or a folder sits at the path, or something that is no folder sits where the path needs a folder.
    public sealed record NotRegular : FileAtCommit;

    public sealed record Binary : FileAtCommit;
}
