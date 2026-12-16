namespace Cade.Application.Verification.Changes;

public sealed record PackageLockSummary
{
    private PackageLockSummary(IReadOnlyList<PackageLockChange>? changes, string? problem)
    {
        Changes = changes;
        Problem = problem;
    }

    public IReadOnlyList<PackageLockChange>? Changes { get; }

    public string? Problem { get; }

    public static PackageLockSummary Of(IReadOnlyList<PackageLockChange> changes) => new(changes, null);

    public static PackageLockSummary Unreadable(string reason) => new(null, reason);
}
