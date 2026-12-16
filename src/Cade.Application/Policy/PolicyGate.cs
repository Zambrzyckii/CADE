using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Tasks;

namespace Cade.Application.Policy;

public static class PolicyGate
{
    public const string WorkflowPrefix = WorkflowsFolder + "/";
    private const string WorkflowsFolder = ".github/workflows";
    private const string GitHubFolder = ".github";
    public const int MaxPathsShown = ItemList.MaxShown;

    // Pure. The never-alone rules read the whole change set. sizeIgnored is only used when a routine category counts lines.
    // On a continued pull request agentChanges is what the agent changed in this attempt. Only its workflow files are held,
    // because CADE pushes nothing else, and the owner's own workflow commits still count for the category.
    public static GateResult Evaluate(
        TaskSpec task, IReadOnlyList<string> labels, ChangeSet changes, VerificationReport report, ProjectPolicy policy,
        IReadOnlyList<PathGlob> sizeIgnored, ChangeSet? agentChanges = null)
    {
        var files = changes.Files;
        var workflows = files.Where(IsWorkflow).ToArray();
        var held = (agentChanges ?? changes).Files.Where(IsWorkflow).ToArray();
        var fired = NeverAloneCategory.All.SelectMany(category => RulesOf(category, task, files, workflows, report, policy)).ToArray();
        var category = fired.Length > 0
            ? fired[0].Category
            : policy.Routine.FirstOrDefault(routine => Holds(routine, task, labels, files, sizeIgnored))?.Name ?? policy.DefaultCategory;
        return new GateResult(category, fired, held);
    }

    private static IEnumerable<FiredRule> RulesOf(
        string category, TaskSpec task, IReadOnlyList<FileChange> files, FileChange[] held, VerificationReport report, ProjectPolicy policy)
    {
        switch (category)
        {
            case NeverAloneCategory.WorkflowsOrCi when held.Length > 0:
                yield return new FiredRule(category, "workflow files changed: " + ItemList.Format([.. held.Select(change => PathMatching(change, IsWorkflowPath))]));
                break;
            case NeverAloneCategory.DeletedFilesOrPublicApi when files.Any(change => change.Kind == ChangeKind.Deleted):
                yield return new FiredRule(
                    category, "files deleted: " + ItemList.Format([.. files.Where(change => change.Kind == ChangeKind.Deleted).Select(change => change.Path)]));
                break;
            case NeverAloneCategory.WeakenedTests:
                foreach (var entry in report.Rungs.Where(rung => rung.Rung == IntegrityRung.RungName).SelectMany(rung => rung.Fired))
                {
                    yield return new FiredRule(category, entry);
                }

                break;
            case NeverAloneCategory.Specification when task.Kind == TaskKind.Spec:
                yield return new FiredRule(category, "the task is a spec");
                break;
        }

        foreach (var rule in policy.NeverAlone.Where(rule => rule.Category == category))
        {
            var touched = files.Where(change => change.TouchesAny(rule.Paths)).ToArray();
            if (touched.Length > 0)
            {
                var patterns = string.Join(", ", rule.Paths.Select(glob => glob.Pattern));
                yield return new FiredRule(
                    category, $"paths match {patterns}: " + ItemList.Format([.. touched.Select(change => PathMatching(change, rule.Paths.MatchesAny))]));
            }
        }
    }

    private static bool Holds(
        RoutineCategory routine, TaskSpec task, IReadOnlyList<string> labels, IReadOnlyList<FileChange> files, IReadOnlyList<PathGlob> sizeIgnored) =>
        (routine.OnlyPaths.Count == 0 || files.All(change => change.IsCoveredBy(routine.OnlyPaths)))
        && (routine.Kinds.Count == 0 || routine.Kinds.Contains(task.Kind))
        && (routine.Labels.Count == 0 || routine.Labels.Any(labels.Contains))
        && (routine.MaxLines is not { } maxLines || LinesOf(files, sizeIgnored) <= maxLines);

    private static int LinesOf(IReadOnlyList<FileChange> files, IReadOnlyList<PathGlob> sizeIgnored) =>
        files.Where(change => !change.IsCoveredBy(sizeIgnored) && !change.IsBinary).Sum(change => change.AddedLines.Count + change.RemovedLines.Count);

    private static bool IsWorkflow(FileChange change) => IsWorkflowPath(change.Path) || (change.OldPath is not null && IsWorkflowPath(change.OldPath));

    private static bool IsWorkflowPath(string path) =>
        path.StartsWith(WorkflowPrefix, StringComparison.OrdinalIgnoreCase)
        || path.Equals(WorkflowsFolder, StringComparison.OrdinalIgnoreCase)
        || path.Equals(GitHubFolder, StringComparison.OrdinalIgnoreCase);

    private static string PathMatching(FileChange change, Func<string, bool> matches) =>
        matches(change.Path) || change.OldPath is null ? change.Path : change.OldPath;
}
