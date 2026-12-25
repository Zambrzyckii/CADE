using System.Text;
using Cade.Domain.Findings;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;

namespace Cade.Application.Night;

/// <summary>
/// Only For builds one, so every part is within its count and its byte budget.
/// The three budgets leave 16000 of PromptTemplate.MaxPromptBytes.
/// That is room for the template, the project instructions and the size limit.
/// </summary>
public sealed record TriageInput
{
    public const int MaxToJudge = 50;
    public const int MaxToJudgeBytes = 56_000;
    public const int MaxContext = 200;
    public const int MaxContextBytes = 32_000;
    public const int MaxIssues = 300;
    public const int MaxIssuesBytes = 16_000;

    /// <summary>The number of days that the judged findings of the context go back. The template names the same number.</summary>
    public const int ContextDays = 30;

    private TriageInput(
        IReadOnlyList<FindingSummary> toJudge, IReadOnlyList<JudgedFinding> context, IReadOnlyList<OpenIssue> issues, int waiting)
    {
        ToJudge = toJudge;
        Context = context;
        Issues = issues;
        Waiting = waiting;
    }

    public IReadOnlyList<FindingSummary> ToJudge { get; }

    public IReadOnlyList<JudgedFinding> Context { get; }

    public IReadOnlyList<OpenIssue> Issues { get; }

    /// <summary>The number of untriaged findings of the repository that this triage does not judge.</summary>
    public int Waiting { get; }

    /// <summary>
    /// Each list comes in the order in which its entries go in.
    /// That is the oldest finding to judge, the newest judged finding and the oldest issue first.
    /// The first entry that does not fit ends its part, so no finding is passed over for a younger one.
    /// The limits of a finding keep one entry far below MaxToJudgeBytes, so at least one finding is always judged.
    /// untriagedCount is the count of every untriaged finding of the repository, which can be more than the list holds.
    /// </summary>
    public static TriageInput For(
        IReadOnlyList<FindingSummary> untriaged, int untriagedCount, IReadOnlyList<JudgedFinding> judged,
        IReadOnlyList<IssueSnapshot> openIssues)
    {
        if (untriaged.Count == 0)
        {
            throw new ArgumentException("A triage needs at least one finding to judge.", nameof(untriaged));
        }

        var toJudge = Fitting(
            untriaged.Take(MaxToJudge), TriageEntries.ForFinding, TriageEntries.Separator, MaxToJudgeBytes);
        var issues = openIssues
            .Where(issue => !issue.IsPullRequest)
            .Take(MaxIssues)
            .Select(issue => new OpenIssue(new IssueNumber(issue.Number), issue.Title));
        return new TriageInput(
            toJudge: toJudge,
            context: Fitting(
                judged.Take(MaxContext), TriageEntries.ForJudgedFinding, TriageEntries.Separator, MaxContextBytes),
            issues: Fitting(issues, TriageEntries.ForIssue, TriageEntries.IssueSeparator, MaxIssuesBytes),
            waiting: Math.Max(untriagedCount, untriaged.Count) - toJudge.Count);
    }

    private static List<T> Fitting<T>(IEnumerable<T> entries, Func<T, string> render, string separator, int maxBytes)
    {
        var kept = new List<T>();
        var used = 0;
        foreach (var entry in entries)
        {
            used += Encoding.UTF8.GetByteCount(render(entry)) + separator.Length;
            if (used > maxBytes)
            {
                break;
            }

            kept.Add(entry);
        }

        return kept;
    }
}
