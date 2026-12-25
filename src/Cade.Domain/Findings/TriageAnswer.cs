using System.Globalization;
using Cade.Domain.Planning;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;

namespace Cade.Domain.Findings;

/// <summary>
/// Only <see cref="Create"/> builds an <see cref="Accepted"/>, so code that takes one never sees an answer that nothing checked.
/// </summary>
public abstract record TriageAnswer
{
    /// <summary>
    /// A sample id, because <see cref="TaskSpec"/> reads a reference by issue number only for the id of an issue task.
    /// The issue has no number yet, and a dependency on the number of the sample is refused like every other.
    /// </summary>
    private static readonly TaskId SampleIssue = IssueTaskIds.For(project: "finding", number: 1);

    public sealed record Accepted : TriageAnswer
    {
        internal Accepted(IReadOnlyList<FindingVerdictItem> items) => Items = items;

        public IReadOnlyList<FindingVerdictItem> Items { get; }
    }

    public sealed record Refused(IReadOnlyList<string> Problems) : TriageAnswer;

    /// <summary>
    /// A broken rule is a problem line that names the finding and not an exception, because an agent wrote the verdicts.
    /// One problem refuses the whole answer, because a partial one would leave findings half judged.
    /// No duplicate names a finding that this answer calls a duplicate too, because two that name each other would both be lost.
    /// </summary>
    public static TriageAnswer Create(
        UncheckedTriage returned, IReadOnlyList<FindingKey> toJudge, IReadOnlyList<FindingKey> context)
    {
        var problems = CoverageProblems(returned, toJudge);
        var known = toJudge.Concat(context).ToHashSet();
        var duplicates = returned.Verdicts
            .Where(verdict => verdict.Verdict == FindingVerdict.Duplicate)
            .Select(verdict => verdict.Finding)
            .ToHashSet();

        var items = new List<FindingVerdictItem>();
        foreach (var verdict in returned.Verdicts)
        {
            var found = new List<string>();
            if (string.IsNullOrWhiteSpace(verdict.Reason) || verdict.Reason.Length > ReviewVerdict.MaxTextLength)
            {
                found.Add($"the reason must have 1 to {ReviewVerdict.MaxTextLength} characters");
            }

            FindingVerdictItem? item = verdict.Verdict switch
            {
                FindingVerdict.File => Filed(verdict, found),
                FindingVerdict.Reject => Rejected(verdict, found),
                FindingVerdict.Duplicate => Duplicated(verdict, known: known, duplicates: duplicates, problems: found),
                _ => throw new ArgumentOutOfRangeException(nameof(returned), verdict.Verdict, "Unknown finding verdict."),
            };
            problems.AddRange(found.Select(problem => ProblemOf(verdict.Finding, problem)));
            if (item is not null)
            {
                items.Add(item);
            }
        }

        return problems.Count == 0 ? new Accepted(items) : new Refused(problems);
    }

    /// <summary>
    /// Refuses a parent or a dependency, which a heading inside the text of a field would give once the owner starts the issue.
    /// Reads the issue with <see cref="TaskSpec"/> as the intake does, so both find the same problems.
    /// </summary>
    public static IReadOnlyList<string> SpecProblems(IssueBody issue)
    {
        var markdown = $"# {issue.Title}\n\n{issue.Render(null, null, [])}";
        if (TaskSpec.Problems(SampleIssue, markdown) is { Count: > 0 } problems)
        {
            return problems;
        }

        var spec = TaskSpec.Parse(id: SampleIssue, markdown: markdown, source: "the issue");
        return
        [
            .. spec.Parent is null ? [] : new[] { "the issue cannot have a parent" },
            .. spec.DependsOn.Count == 0 ? [] : new[] { "the issue cannot have a dependency" },
        ];
    }

    public static string ProblemOf(FindingKey finding, string problem) =>
        string.Create(CultureInfo.InvariantCulture, $"finding {finding}: {problem}");

    private static List<string> CoverageProblems(UncheckedTriage returned, IReadOnlyList<FindingKey> toJudge)
    {
        var verdictsOf = returned.Verdicts.ToLookup(verdict => verdict.Finding);
        return
        [
            .. toJudge.Where(key => !verdictsOf.Contains(key)).Select(key => ProblemOf(key, "it has no verdict")),
            .. verdictsOf
                .Where(verdicts => verdicts.Count() > 1)
                .Select(verdicts => ProblemOf(verdicts.Key, "it has more than one verdict")),
            .. verdictsOf
                .Where(verdicts => !toJudge.Contains(verdicts.Key))
                .Select(verdicts => ProblemOf(verdicts.Key, "it is not one of the findings to judge")),
        ];
    }

    private static FindingVerdictItem.File? Filed(UncheckedVerdict verdict, List<string> problems)
    {
        if (verdict.DuplicateOfFinding is not null || verdict.DuplicateOfIssue is not null)
        {
            problems.Add("only a duplicate names another finding or an issue");
        }

        if (verdict.Issue is not { } issue)
        {
            problems.Add("a finding to file needs an issue");
            return null;
        }

        if (issue.Kind == TaskKind.Epic)
        {
            problems.Add("the issue cannot be an epic");
        }

        if (!TaskTitle.TryParse(issue.Title, out var title, out var rule))
        {
            problems.Add(rule);
            return null;
        }

        var body = new IssueBody(
            Title: title,
            Goal: issue.Goal,
            AcceptanceCriteria: issue.AcceptanceCriteria,
            Kind: issue.Kind,
            Area: issue.Area,
            OutOfScope: issue.OutOfScope);
        problems.AddRange(SpecProblems(body));
        return new FindingVerdictItem.File(verdict.Finding, verdict.Reason, body);
    }

    private static FindingVerdictItem.Reject Rejected(UncheckedVerdict verdict, List<string> problems)
    {
        if (verdict.Issue is not null || verdict.DuplicateOfFinding is not null || verdict.DuplicateOfIssue is not null)
        {
            problems.Add("a rejected finding has no issue and names no duplicate");
        }

        return new FindingVerdictItem.Reject(verdict.Finding, verdict.Reason);
    }

    private static FindingVerdictItem? Duplicated(
        UncheckedVerdict verdict, HashSet<FindingKey> known, HashSet<FindingKey> duplicates, List<string> problems)
    {
        if (verdict.Issue is not null)
        {
            problems.Add("only a finding to file has an issue");
        }

        switch (verdict.DuplicateOfFinding, verdict.DuplicateOfIssue)
        {
            case ({ } original, null):
                if (DuplicateProblem(verdict.Finding, original, known: known, duplicates: duplicates) is { } problem)
                {
                    problems.Add(problem);
                }

                return new FindingVerdictItem.DuplicateOfFinding(
                    Finding: verdict.Finding, Reason: verdict.Reason, Original: original);
            case (null, { } issue):
                if (issue.Value < 1)
                {
                    problems.Add("the issue of a duplicate must have a number above 0");
                }

                return new FindingVerdictItem.DuplicateOfIssue(verdict.Finding, verdict.Reason, issue);
            default:
                problems.Add("a duplicate names either one finding or one issue");
                return null;
        }
    }

    private static string? DuplicateProblem(
        FindingKey finding, FindingKey original, HashSet<FindingKey> known, HashSet<FindingKey> duplicates) =>
        original == finding ? "a duplicate cannot name itself"
        : !known.Contains(original) ? $"it is called a duplicate of finding {original}, which CADE did not show"
        : duplicates.Contains(original)
            ? $"it is called a duplicate of finding {original}, which this answer calls a duplicate too"
        : null;
}
