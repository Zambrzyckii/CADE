using System.Globalization;
using Cade.Application.Verification.Changes;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder.Rungs;

public sealed class SpecificationGateRung : ILadderRung
{
    public const string RungName = "Specification gate";

    public string Name => RungName;

    public RungResult Evaluate(LadderEvidence evidence)
    {
        var rules = evidence.Project.Specification;
        if (rules is null)
        {
            return new RungResult(Name, RungStatus.Skipped, "not configured for this project", null, []);
        }

        var atBase = PendingScenarios.Parse(evidence.PendingAtBase, rules.PendingFile);
        var files = evidence.Changes.Files;
        if (evidence.PendingAtHead is null && ReplacesPendingFile(rules, files))
        {
            return Fail($"the pending scenarios file is invalid: {rules.PendingFile} is not a regular file at the head commit");
        }

        IReadOnlyList<PendingScenario> head;
        try
        {
            head = PendingScenarios.Parse(evidence.PendingAtHead, rules.PendingFile);
        }
        catch (InvalidInputException error)
        {
            return Fail("the pending scenarios file is invalid: " + error.Message);
        }

        return evidence.Spec.Kind switch
        {
            TaskKind.Spec => Spec(evidence.Spec, rules, files, atBase, head),
            TaskKind.Feature => Feature(evidence.Spec, rules, files, atBase, head),
            TaskKind.Fix => Fix(rules, files, atBase, head),
            TaskKind.Chore => Chore(rules, files),
            _ => throw new ArgumentOutOfRangeException(nameof(evidence), evidence.Spec.Kind, "Unknown task kind."),
        };
    }

    // ReadFile gives null for a link as well as for a missing file. A change that is not a deletion and sits at the pending
    // file or at one of its folders is a file or a link where the pending file should be, so the head is not simply empty.
    private static bool ReplacesPendingFile(SpecificationRules rules, IReadOnlyList<FileChange> files) =>
        files.Any(file => file.Kind != ChangeKind.Deleted
            && (file.Path == rules.PendingFile || rules.PendingFile.StartsWith(file.Path + "/", StringComparison.Ordinal)));

    private RungResult Spec(
        TaskSpec task, SpecificationRules rules, IReadOnlyList<FileChange> files, IReadOnlyList<PendingScenario> atBase,
        IReadOnlyList<PendingScenario> head)
    {
        var outside = ChangedPaths(files)
            .Where(path => !IsScenario(rules, path) && !IsDriver(rules, path) && path != rules.PendingFile)
            .ToArray();
        if (outside.Length > 0)
        {
            return Fail($"a spec task may change only scenarios, driver code and {rules.PendingFile}: {ItemList.Format(outside)}");
        }

        if (!files.Any(file => file.TouchesAny(rules.Scenarios)))
        {
            return Fail("a spec task must add or change a scenario");
        }

        var removed = atBase.Except(head).ToArray();
        if (removed.Length > 0)
        {
            return Fail("a spec task may not remove pending lines: " + Lines(removed));
        }

        var added = head.Except(atBase).ToArray();
        var foreign = added.Where(line => line.Task != task.Id).ToArray();
        return foreign.Length > 0
            ? Fail("a spec task may add pending lines only for itself: " + Lines(foreign))
            : Pass(string.Create(CultureInfo.InvariantCulture, $"spec task, {added.Length} pending scenarios added"));
    }

    private RungResult Feature(
        TaskSpec task, SpecificationRules rules, IReadOnlyList<FileChange> files, IReadOnlyList<PendingScenario> atBase,
        IReadOnlyList<PendingScenario> head)
    {
        var touched = ChangedPaths(files).Where(path => IsScenario(rules, path) || IsDriver(rules, path)).ToArray();
        if (touched.Length > 0)
        {
            return Fail("a feature task may not change scenarios or driver code: " + ItemList.Format(touched));
        }

        var released = atBase.Where(line => task.DependsOn.Contains(line.Task)).ToArray();
        var missing = head.Intersect(released).ToArray();
        var unexpected = head.Except(atBase).Concat(atBase.Except(released).Except(head)).ToArray();
        if (missing.Length == 0 && unexpected.Length == 0)
        {
            return Pass(string.Create(CultureInfo.InvariantCulture, $"feature task, {released.Length} pending scenarios released"));
        }

        var problems = new List<string>();
        if (missing.Length > 0)
        {
            problems.Add("missing removal: " + Lines(missing));
        }

        if (unexpected.Length > 0)
        {
            problems.Add("unexpected change: " + Lines(unexpected));
        }

        return Fail(
            "a feature task must remove exactly the pending lines of its spec dependencies " + string.Join(' ', problems.Select(p => $"({p})")));
    }

    private RungResult Fix(
        SpecificationRules rules, IReadOnlyList<FileChange> files, IReadOnlyList<PendingScenario> atBase, IReadOnlyList<PendingScenario> head)
    {
        var driver = ChangedPaths(files).Where(path => IsDriver(rules, path)).ToArray();
        if (driver.Length > 0)
        {
            return Fail("a fix task may not change driver code: " + ItemList.Format(driver));
        }

        var rewritten = files
            .Where(file => file.TouchesAny(rules.Scenarios) && !IsOnlyAdded(file))
            .SelectMany(file => ChangedPaths([file]).Where(path => IsScenario(rules, path)))
            .Distinct()
            .ToArray();
        if (rewritten.Length > 0)
        {
            return Fail("a fix task may only add scenarios: " + ItemList.Format(rewritten));
        }

        return atBase.ToHashSet().SetEquals(head)
            ? Pass("fix task, scenarios only added")
            : Fail($"a fix task may not change {rules.PendingFile}");
    }

    private RungResult Chore(SpecificationRules rules, IReadOnlyList<FileChange> files)
    {
        var touched = ChangedPaths(files).Where(path => IsScenario(rules, path) || IsDriver(rules, path) || path == rules.PendingFile).ToArray();
        return touched.Length > 0
            ? Fail($"a chore may not change scenarios, driver code or {rules.PendingFile}: {ItemList.Format(touched)}")
            : Pass("chore, no scenario changed");
    }

    private static bool IsOnlyAdded(FileChange file) =>
        file.Kind == ChangeKind.Added || (file.Kind == ChangeKind.Modified && !file.IsBinary && file.RemovedLines.Count == 0);

    private static bool IsScenario(SpecificationRules rules, string path) => rules.Scenarios.MatchesAny(path);

    private static bool IsDriver(SpecificationRules rules, string path) => rules.Driver.MatchesAny(path);

    private static IEnumerable<string> ChangedPaths(IEnumerable<FileChange> files) =>
        files.SelectMany(file => file.OldPath is null ? [file.Path] : new[] { file.Path, file.OldPath }).Distinct();

    private static string Lines(IReadOnlyList<PendingScenario> lines) => ItemList.Format([.. lines.Select(line => line.ToString())]);

    private RungResult Pass(string summary) => new(Name, RungStatus.Passed, summary, null, []);

    private RungResult Fail(string text) => new(Name, RungStatus.Failed, text, text, []);
}
