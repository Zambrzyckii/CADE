using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Tasks;

namespace Cade.Application.Policy;

public static class PolicyGate
{
    public const string WorkflowPrefix = WorkflowsFolder + "/";
    public const int MaxPathsShown = ItemList.MaxShown;
    private const string WorkflowsFolder = GitHubFolder + "/workflows";
    private const string GitHubFolder = ".github";

    /// <summary>
    /// The two folders are listed themselves, because a symlink at either can bring in workflows with no changed path below.
    /// </summary>
    private static readonly string[] WorkflowPaths = [GitHubFolder, WorkflowsFolder, WorkflowPrefix];

    /// <summary>
    /// Pure.
    /// The category is read from changes, the whole change set, so the workflow commits of the owner count for it.
    /// Only the workflow files of ownChanges, the change of the agent in this attempt, are held, as CADE pushes nothing else.
    /// sizeIgnored matters only when a routine category counts lines.
    /// </summary>
    public static GateResult Evaluate(
        TaskSpec task, IReadOnlyList<string> labels, ChangeSet changes, ChangeSet ownChanges, VerificationReport report,
        ProjectPolicy policy, IReadOnlyList<PathGlob> sizeIgnored)
    {
        var files = changes.Files;
        var fired = NeverAloneCategory.All
            .SelectMany(category => BuiltInRules(category, task, files, report).Concat(ConfiguredRules(category, files, policy)))
            .ToArray();
        var category = CategoryOf(fired, task, labels, files, policy, sizeIgnored);
        var held = ownChanges.Files.Where(TouchesWorkflow).ToArray();
        return new GateResult(category, fired, held);
    }

    private static IEnumerable<FiredRule> BuiltInRules(
        string category, TaskSpec task, IReadOnlyList<FileChange> files, VerificationReport report)
    {
        switch (category)
        {
            case NeverAloneCategory.WorkflowsOrCi when files.Any(TouchesWorkflow):
                var workflows = files.Where(TouchesWorkflow).Select(change => PathMatching(change, IsWorkflowPath));
                yield return new FiredRule(Category: category, Detail: "workflow files changed: " + Listed(workflows));
                break;
            case NeverAloneCategory.DeletedFilesOrPublicApi when files.Any(IsDeleted):
                var deleted = files.Where(IsDeleted).Select(change => change.Path);
                yield return new FiredRule(Category: category, Detail: "files deleted: " + Listed(deleted));
                break;
            case NeverAloneCategory.WeakenedTests:
                foreach (var entry in report.Rungs.Where(rung => rung.Rung == IntegrityRung.RungName)
                    .SelectMany(rung => rung.Fired))
                {
                    yield return new FiredRule(Category: category, Detail: entry);
                }

                break;
            case NeverAloneCategory.Specification when task.Kind == TaskKind.Spec:
                yield return new FiredRule(Category: category, Detail: "the task is a spec");
                break;
        }
    }

    private static bool TouchesWorkflow(FileChange change) =>
        IsWorkflowPath(change.Path) || (change.Rename is not null && IsWorkflowPath(change.Rename.OldPath));

    /// <summary><see cref="PathGlob"/> is not used, because it compares letter case and this check ignores it.</summary>
    private static bool IsWorkflowPath(string path) =>
        WorkflowPaths.Any(workflowPath => workflowPath.EndsWith('/')
            ? path.StartsWith(workflowPath, StringComparison.OrdinalIgnoreCase)
            : path.Equals(workflowPath, StringComparison.OrdinalIgnoreCase));

    /// <summary>Gives the path that made the rule fire, so a file renamed out of the match shows its old path.</summary>
    private static string PathMatching(FileChange change, Func<string, bool> matches) =>
        matches(change.Path) || change.Rename is null ? change.Path : change.Rename.OldPath;

    private static string Listed(IEnumerable<string> paths) => ItemList.Format([.. paths]);

    private static bool IsDeleted(FileChange change) => change.Kind == ChangeKind.Deleted;

    private static IEnumerable<FiredRule> ConfiguredRules(string category, IReadOnlyList<FileChange> files, ProjectPolicy policy)
    {
        foreach (var rule in policy.NeverAlone.Where(rule => rule.Category == category))
        {
            var touched = files.Where(change => change.TouchesAny(rule.Paths)).ToArray();
            if (touched.Length > 0)
            {
                var patterns = string.Join(", ", rule.Paths.Select(glob => glob.Value));
                var paths = touched.Select(change => PathMatching(change, rule.Paths.MatchesAny));
                yield return new FiredRule(Category: category, Detail: $"paths match {patterns}: " + Listed(paths));
            }
        }
    }

    /// <summary>
    /// fired must keep the order of <see cref="NeverAloneCategory.All"/>, so its first rule names the category that ranks first.
    /// </summary>
    private static string CategoryOf(
        FiredRule[] fired, TaskSpec task, IReadOnlyList<string> labels, IReadOnlyList<FileChange> files,
        ProjectPolicy policy, IReadOnlyList<PathGlob> sizeIgnored)
    {
        if (fired.Length > 0)
        {
            return fired[0].Category;
        }

        var routine = policy.Routine.FirstOrDefault(candidate => Holds(candidate, task, labels, files, sizeIgnored));
        return routine?.Name ?? policy.DefaultCategory;
    }

    private static bool Holds(
        RoutineCategory routine, TaskSpec task, IReadOnlyList<string> labels, IReadOnlyList<FileChange> files,
        IReadOnlyList<PathGlob> sizeIgnored) =>
        (routine.OnlyPaths.Count == 0 || files.All(change => change.IsCoveredBy(routine.OnlyPaths)))
        && (routine.Kinds.Count == 0 || routine.Kinds.Contains(task.Kind))
        && (routine.Labels.Count == 0 || routine.Labels.Any(labels.Contains))
        && (routine.MaxLines is not { } maxLines || LinesOf(files, sizeIgnored) <= maxLines);

    private static int LinesOf(IReadOnlyList<FileChange> files, IReadOnlyList<PathGlob> sizeIgnored) =>
        files.Where(change => !change.IsCoveredBy(sizeIgnored) && !change.IsBinary)
            .Sum(change => change.AddedLines.Count + change.RemovedLines.Count);
}
