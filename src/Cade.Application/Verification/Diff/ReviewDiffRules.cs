using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Diff;

public sealed record ReviewDiffRules(
    IReadOnlyList<PathGlob> ShownInFull, IReadOnlyList<PathGlob> NotShown, IReadOnlyList<PathGlob> PackageLocks)
{
    public static ReviewDiffRules None { get; } = new([], [], []);
}
