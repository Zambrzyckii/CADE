namespace Cade.Adapters.Local.Harness.Verification;

internal sealed class ReviewDocument
{
    public List<string> ShownInFull { get; init; } = [];

    public List<string> NotShown { get; init; } = [];

    public List<string> PackageLocks { get; init; } = [];
}
