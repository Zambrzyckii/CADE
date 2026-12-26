namespace Cade.Application.Verification.Changes;

internal static class FileChangeMatching
{
    /// <summary>
    /// A renamed file leaves the globs only when both its paths match, so a file moved into an ignored folder still counts.
    /// </summary>
    public static bool IsCoveredBy(this FileChange change, IReadOnlyList<PathGlob> globs) =>
        globs.MatchesAny(change.Path) && (change.Rename is null || globs.MatchesAny(change.Rename.OldPath));

    public static bool TouchesAny(this FileChange change, IReadOnlyList<PathGlob> globs) =>
        globs.MatchesAny(change.Path) || (change.Rename is not null && globs.MatchesAny(change.Rename.OldPath));

    public static bool MatchesAny(this IReadOnlyList<PathGlob> globs, string path) => globs.Any(glob => glob.Matches(path));
}
