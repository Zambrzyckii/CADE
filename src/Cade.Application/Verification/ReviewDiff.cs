namespace Cade.Application.Verification;

public static class ReviewDiff
{
    public const int MaxBytes = 60_000;

    private const string LeftOutPrefix = "Left out of this diff, generated or lock files: ";
    private const string TruncatedMarker = "[diff truncated]";

    public static string Build(ChangeSet changes, IReadOnlyList<PathGlob> leftOut)
    {
        var files = changes.Files.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray();
        var skipped = files.Where(file => leftOut.Any(glob => glob.Matches(file.Path))).ToArray();
        var shown = files.Except(skipped);

        var lines = new List<string>();
        if (skipped.Length > 0)
        {
            lines.Add(LeftOutPrefix + string.Join(", ", skipped.Select(file => file.Path)));
        }

        foreach (var file in shown.Where(file => file.Patch.Length > 0))
        {
            lines.AddRange(file.Patch.TrimEnd('\n').Split('\n'));
        }

        return WholeLines.Within(lines, MaxBytes, TruncatedMarker);
    }
}
