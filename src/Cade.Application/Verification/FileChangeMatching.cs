namespace Cade.Application.Verification;

internal static class FileChangeMatching
{
    // A renamed file leaves the globs only when both its paths match, so a file moved into an ignored folder still counts.
    public static bool IsCoveredBy(this FileChange change, IReadOnlyList<PathGlob> globs) =>
        MatchesAny(globs, change.Path) && (change.OldPath is null || MatchesAny(globs, change.OldPath));

    public static bool TouchesAny(this FileChange change, IReadOnlyList<PathGlob> globs) =>
        MatchesAny(globs, change.Path) || (change.OldPath is not null && MatchesAny(globs, change.OldPath));

    private static bool MatchesAny(IReadOnlyList<PathGlob> globs, string path) => globs.Any(glob => glob.Matches(path));
}
