using System.Globalization;
using Cade.Application.Ports;
using Cade.Application.Verification.Changes;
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
            return RungResult.Skipped(Name);
        }

        var atBase = PendingScenarios.Parse(TextAtBase(evidence.PendingAtBase), rules.PendingFile);
        var files = evidence.Changes.Files;
        if (evidence.PendingAtHead is FileAtCommit.NotRegular or FileAtCommit.Binary)
        {
            return RungResult.Failed(
                rung: Name,
                text: $"the pending scenarios file is invalid: {rules.PendingFile} is not a regular file at the head commit",
                fired: []);
        }

        if (!PendingScenarios.TryParse(TextAtHead(evidence.PendingAtHead), rules.PendingFile, out var head, out var problem))
        {
            return RungResult.Failed(rung: Name, text: "the pending scenarios file is invalid: " + problem, fired: []);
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

    /// <summary>
    /// A missing file and one that is not regular have no lines.
    /// The verifying stage throws for a binary file at the base before the gate runs.
    /// </summary>
    private static string? TextAtBase(FileAtCommit? file) => file switch
    {
        FileAtCommit.Text text => text.Content,
        FileAtCommit.Missing or FileAtCommit.NotRegular => null,
        FileAtCommit.Binary => throw new InvalidOperationException("A binary pending file at the base commit reached the gate."),
        null => throw new InvalidOperationException("The evidence holds no read of the pending file at the base commit."),
        _ => throw new InvalidOperationException($"Unknown file at commit {file.GetType().Name}."),
    };

    /// <summary>A file that is not regular or is binary at the head fails the gate before its text is read.</summary>
    private static string? TextAtHead(FileAtCommit? file) => file switch
    {
        FileAtCommit.Text text => text.Content,
        FileAtCommit.Missing => null,
        FileAtCommit.NotRegular or FileAtCommit.Binary => throw new InvalidOperationException(
            "A pending file at the head commit that is not regular text got past the check that fails the gate."),
        null => throw new InvalidOperationException("The evidence holds no read of the pending file at the head commit."),
        _ => throw new InvalidOperationException($"Unknown file at commit {file.GetType().Name}."),
    };

    private RungResult Spec(
        TaskSpec task, SpecificationRules rules, IReadOnlyList<FileChange> files, IReadOnlyList<PendingScenario> atBase,
        IReadOnlyList<PendingScenario> head)
    {
        var outside = ChangedPaths(files)
            .Where(path => !IsScenario(rules, path) && !IsDriver(rules, path) && path != rules.PendingFile)
            .ToArray();
        if (outside.Length > 0)
        {
            return RungResult.Failed(
                rung: Name,
                text: $"a spec task may change only scenarios, driver code and {rules.PendingFile}: {ItemList.Format(outside)}",
                fired: []);
        }

        if (!files.Any(file => file.TouchesAny(rules.Scenarios)))
        {
            return RungResult.Failed(rung: Name, text: "a spec task must add or change a scenario", fired: []);
        }

        var removed = atBase.Except(head).ToArray();
        if (removed.Length > 0)
        {
            return RungResult.Failed(rung: Name, text: "a spec task may not remove pending lines: " + Lines(removed), fired: []);
        }

        var added = head.Except(atBase).ToArray();
        var foreign = added.Where(line => line.Task != task.Id).ToArray();
        return foreign.Length > 0
            ? RungResult.Failed(
                rung: Name,
                text: "a spec task may add pending lines only for itself: " + Lines(foreign),
                fired: [])
            : RungResult.Passed(
                rung: Name,
                summary: string.Create(CultureInfo.InvariantCulture, $"spec task, {added.Length} pending scenarios added"));
    }

    private RungResult Feature(
        TaskSpec task, SpecificationRules rules, IReadOnlyList<FileChange> files, IReadOnlyList<PendingScenario> atBase,
        IReadOnlyList<PendingScenario> head)
    {
        var touched = ChangedPaths(files).Where(path => IsScenario(rules, path) || IsDriver(rules, path)).ToArray();
        if (touched.Length > 0)
        {
            return RungResult.Failed(
                rung: Name,
                text: "a feature task may not change scenarios or driver code: " + ItemList.Format(touched),
                fired: []);
        }

        var released = atBase.Where(line => task.DependsOn.Contains(line.Task)).ToArray();
        var missing = head.Intersect(released).ToArray();
        var addedAtHead = head.Except(atBase);
        var droppedUnreleased = atBase.Except(released).Except(head);
        var unexpected = addedAtHead.Concat(droppedUnreleased).ToArray();
        if (missing.Length == 0 && unexpected.Length == 0)
        {
            return RungResult.Passed(
                rung: Name,
                summary: string.Create(
                    CultureInfo.InvariantCulture,
                    $"feature task, {released.Length} pending scenarios released"));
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

        return RungResult.Failed(
            rung: Name,
            text: "a feature task must remove exactly the pending lines of its spec dependencies "
            + string.Join(' ', problems.Select(p => $"({p})")),
            fired: []);
    }

    private RungResult Fix(
        SpecificationRules rules, IReadOnlyList<FileChange> files, IReadOnlyList<PendingScenario> atBase,
        IReadOnlyList<PendingScenario> head)
    {
        var driver = ChangedPaths(files).Where(path => IsDriver(rules, path)).ToArray();
        if (driver.Length > 0)
        {
            return RungResult.Failed(
                rung: Name,
                text: "a fix task may not change driver code: " + ItemList.Format(driver),
                fired: []);
        }

        var rewritten = files
            .Where(file => file.TouchesAny(rules.Scenarios) && !IsOnlyAdded(file))
            .SelectMany(file => ChangedPaths([file]).Where(path => IsScenario(rules, path)))
            .Distinct()
            .ToArray();
        if (rewritten.Length > 0)
        {
            return RungResult.Failed(
                rung: Name,
                text: "a fix task may only add scenarios: " + ItemList.Format(rewritten),
                fired: []);
        }

        return atBase.ToHashSet().SetEquals(head)
            ? RungResult.Passed(rung: Name, summary: "fix task, scenarios only added")
            : RungResult.Failed(rung: Name, text: $"a fix task may not change {rules.PendingFile}", fired: []);
    }

    private RungResult Chore(SpecificationRules rules, IReadOnlyList<FileChange> files)
    {
        var touched = ChangedPaths(files)
            .Where(path => IsScenario(rules, path) || IsDriver(rules, path) || path == rules.PendingFile)
            .ToArray();
        return touched.Length > 0
            ? RungResult.Failed(
                rung: Name,
                text: $"a chore may not change scenarios, driver code or {rules.PendingFile}: {ItemList.Format(touched)}",
                fired: [])
            : RungResult.Passed(rung: Name, summary: "chore, no scenario changed");
    }

    private static bool IsOnlyAdded(FileChange file) =>
        file.Kind == ChangeKind.Added || (file.Kind == ChangeKind.Modified && !file.IsBinary && file.RemovedLines.Count == 0);

    private static bool IsScenario(SpecificationRules rules, string path) => rules.Scenarios.MatchesAny(path);

    private static bool IsDriver(SpecificationRules rules, string path) => rules.Driver.MatchesAny(path);

    private static IEnumerable<string> ChangedPaths(IEnumerable<FileChange> files) =>
        files.SelectMany(file => file.Rename is null ? [file.Path] : new[] { file.Path, file.Rename.OldPath }).Distinct();

    private static string Lines(IReadOnlyList<PendingScenario> lines) =>
        ItemList.Format([.. lines.Select(line => line.ToString())]);
}
