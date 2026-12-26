using System.Globalization;
using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Ladder.Rungs;

public sealed class IntegrityRung : ILadderRung
{
    public const string RungName = "Integrity";

    public string Name => RungName;

    public RungResult Evaluate(LadderEvidence evidence)
    {
        var rules = evidence.Project.Integrity;
        var changes = evidence.OwnChanges.Files;
        var testFiles = evidence.Project.TestFiles;
        var tests = changes.Where(change => change.TouchesAny(testFiles)).ToArray();
        var fired = new List<string>();

        var deleted = tests
            .Where(change => IsDeleted(change, testFiles))
            .Select(change => change.Rename is { } rename ? rename.OldPath : change.Path)
            .ToArray();
        if (deleted.Length > 0)
        {
            fired.Add($"deleted-test-file ({ItemList.Format(deleted)})");
        }

        var casesRemoved = Count(tests.SelectMany(change => change.RemovedLines), rules.TestCaseMarkers);
        var casesAdded = Count(tests.SelectMany(change => change.AddedLines), rules.TestCaseMarkers);
        if (casesRemoved > casesAdded)
        {
            fired.Add(string.Create(
                CultureInfo.InvariantCulture, $"removed-test-case ({casesRemoved} removed, {casesAdded} added)"));
        }

        var skipped = tests.Where(change => Count(change.AddedLines, rules.SkipMarkers) > 0)
            .Select(change => change.Path).ToArray();
        if (skipped.Length > 0)
        {
            fired.Add($"added-skip-marker ({ItemList.Format(skipped)})");
        }

        var assertionsRemoved = Count(tests.SelectMany(change => change.RemovedLines), rules.AssertionMarkers);
        var assertionsAdded = Count(tests.SelectMany(change => change.AddedLines), rules.AssertionMarkers);
        if (assertionsAdded < assertionsRemoved)
        {
            fired.Add(string.Create(
                CultureInfo.InvariantCulture, $"fewer-assertions ({assertionsRemoved} removed, {assertionsAdded} added)"));
        }

        var config = changes
            .Where(change => change.TouchesAny(rules.ConfigFiles))
            .Select(change => rules.ConfigFiles.Any(glob => glob.Matches(change.Path)) || change.Rename is not { } rename
                ? change.Path
                : rename.OldPath)
            .ToArray();
        if (config.Length > 0)
        {
            fired.Add($"changed-test-config ({ItemList.Format(config)})");
        }

        return fired.Count == 0
            ? RungResult.Passed(rung: Name, summary: "no rule fired")
            : new RungResult(Name, RungStatus.Recorded, "rules fired: " + string.Join(", ", fired), null, fired);
    }

    private static bool IsDeleted(FileChange change, IReadOnlyList<PathGlob> testFiles)
    {
        if (change.Kind == ChangeKind.Deleted)
        {
            return true;
        }

        return change.Kind == ChangeKind.Renamed && !testFiles.Any(glob => glob.Matches(change.Path));
    }

    private static int Count(IEnumerable<string> lines, IReadOnlyList<string> markers) =>
        lines.Sum(line => markers.Sum(marker => Occurrences(line, marker)));

    private static int Occurrences(string line, string marker)
    {
        var count = 0;
        var index = 0;
        while (marker.Length > 0 && (index = line.IndexOf(marker, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += marker.Length;
        }

        return count;
    }
}
