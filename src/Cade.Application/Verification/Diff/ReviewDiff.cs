using System.Globalization;
using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Diff;

public static class ReviewDiff
{
    public const int MaxBytes = 60_000;
    public const int MaxLockLines = 200;

    private const string LeftOutPrefix = "Left out of this diff, generated or lock files: ";
    private const string TruncatedMarker = "[diff truncated]";
    private const string Unversioned = "unversioned";

    public static ReviewDiffText Prepare(ChangeSet changes, IReadOnlyList<PathGlob> leftOut) =>
        Prepare(changes, leftOut, ReviewDiffRules.None, new Dictionary<string, PackageLockSummary>());

    public static ReviewDiffText Prepare(
        ChangeSet changes, IReadOnlyList<PathGlob> leftOut, ReviewDiffRules rules,
        IReadOnlyDictionary<string, PackageLockSummary> locks)
    {
        var byTreatment = changes.Files
            .OrderBy(file => file.Path, StringComparer.Ordinal)
            .ToLookup(file => TreatmentOf(file, leftOut, rules));
        var skipped = byTreatment[ReviewDiffTreatment.LeftOut].ToArray();

        var lines = new List<string>();
        if (skipped.Length > 0)
        {
            lines.Add(LeftOutPrefix + string.Join(", ", skipped.Select(file => file.Path)));
        }

        foreach (var file in byTreatment[ReviewDiffTreatment.LockSummary])
        {
            lines.AddRange(LockBlock(file.Path, locks.GetValueOrDefault(file.Path)));
        }

        foreach (var file in byTreatment[ReviewDiffTreatment.Shown].Where(file => file.Patch.Length > 0))
        {
            lines.AddRange(file.Patch.TrimEnd('\n').Split('\n'));
        }

        var (text, cut) = Text.WholeLines(lines, MaxBytes, TruncatedMarker);
        return new ReviewDiffText(text, cut);
    }

    public static IReadOnlyList<FileChange> PackageLocksOf(
        ChangeSet changes, IReadOnlyList<PathGlob> leftOut, ReviewDiffRules rules) =>
        [.. changes.Files
            .Where(file => TreatmentOf(file, leftOut, rules) == ReviewDiffTreatment.LockSummary)
            .OrderBy(file => file.Path, StringComparer.Ordinal)];

    private static ReviewDiffTreatment TreatmentOf(FileChange file, IReadOnlyList<PathGlob> leftOut, ReviewDiffRules rules)
    {
        var ignored = file.IsCoveredBy(leftOut);
        if (ignored && file.IsCoveredBy(rules.ShownInFull) && !file.IsCoveredBy(rules.NotShown))
        {
            return ReviewDiffTreatment.Shown;
        }

        if (file.IsCoveredBy(rules.PackageLocks))
        {
            return ReviewDiffTreatment.LockSummary;
        }

        return ignored ? ReviewDiffTreatment.LeftOut : ReviewDiffTreatment.Shown;
    }

    private static List<string> LockBlock(string path, PackageLockSummary? summary)
    {
        var header = "Package lock " + path + ":";
        if (summary is not PackageLockSummary.Compared { Changes: var changes })
        {
            var problem = summary is PackageLockSummary.Unreadable unreadable ? unreadable.Problem : "no summary was built";
            return [$"{header} could not be read, {problem}"];
        }

        var lines = new List<string> { header };
        lines.AddRange(InOrder(changes.Where(change => change.Kind == PackageLockChangeKind.SourceChanged)).Select(Describe));
        var others = InOrder(changes.Where(change => change.Kind != PackageLockChangeKind.SourceChanged)).ToArray();
        lines.AddRange(others.Take(MaxLockLines).Select(Describe));
        if (others.Length > MaxLockLines)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"and {others.Length - MaxLockLines} more"));
        }

        return lines;
    }

    private static IOrderedEnumerable<PackageLockChange> InOrder(IEnumerable<PackageLockChange> changes) => changes
        .OrderBy(change => change.Name, StringComparer.Ordinal)
        .ThenBy(change => change.Kind)
        .ThenBy(change => change.OldVersion, StringComparer.Ordinal)
        .ThenBy(change => change.NewVersion, StringComparer.Ordinal);

    private static string Describe(PackageLockChange change) => change.Kind switch
    {
        PackageLockChangeKind.Added => $"added {change.Name} {change.NewVersion ?? Unversioned}",
        PackageLockChangeKind.Removed => $"removed {change.Name} {change.OldVersion ?? Unversioned}",
        PackageLockChangeKind.VersionChanged => DescribeVersionChange(change),
        PackageLockChangeKind.SourceChanged => $"changed source of {change.Name} {change.NewVersion ?? Unversioned}",
        _ => throw new ArgumentOutOfRangeException(nameof(change), change.Kind, "Unknown package lock change kind."),
    };

    private static string DescribeVersionChange(PackageLockChange change) =>
        $"changed {change.Name} {change.OldVersion ?? Unversioned} to {change.NewVersion ?? Unversioned}";
}
