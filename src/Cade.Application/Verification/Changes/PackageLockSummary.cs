namespace Cade.Application.Verification.Changes;

public abstract record PackageLockSummary
{
    public sealed record Compared(IReadOnlyList<PackageLockChange> Changes) : PackageLockSummary;

    public sealed record Unreadable(string Problem) : PackageLockSummary;
}
