namespace Cade.Application.Verification;

public sealed record ReviewDiffRules(
    IReadOnlyList<PathGlob> ShownInFull, IReadOnlyList<PathGlob> NotShown, IReadOnlyList<PathGlob> PackageLocks)
{
    public static ReviewDiffRules None { get; } = new([], [], []);
}
