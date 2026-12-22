using System.Diagnostics.CodeAnalysis;
using Cade.Domain.Agents;

namespace Cade.Domain.Reviews;

public sealed record ReviewVerdict : IStructuredAnswer
{
    public const int MaxTextLength = 2000;
    public const int MaxItems = 50;

    private ReviewVerdict(
        ReviewApproval approval,
        IReadOnlyList<string> reasons,
        MergeRecommendation recommendation,
        IReadOnlyList<ReviewFinding> findings)
    {
        Approval = approval;
        Reasons = reasons;
        Recommendation = recommendation;
        Findings = findings;
    }

    public ReviewApproval Approval { get; }
    public IReadOnlyList<string> Reasons { get; }
    public MergeRecommendation Recommendation { get; }
    public IReadOnlyList<ReviewFinding> Findings { get; }

    // For a verdict CADE builds from one it already holds, so a value that TryCreate refuses is a bug and throws
    // ArgumentException with the problem.
    public static ReviewVerdict Create(
        ReviewApproval approval,
        IReadOnlyList<string> reasons,
        MergeRecommendation recommendation,
        IReadOnlyList<ReviewFinding> findings) =>
        TryCreate(
            approval: approval, reasons: reasons, recommendation: recommendation, findings: findings, verdict: out var verdict,
            problem: out var problem)
            ? verdict
            : throw new ArgumentException(problem);

    // The values of a reviewer's verdict are agent written, so a broken rule is a problem and not an exception.
    public static bool TryCreate(
        ReviewApproval approval,
        IReadOnlyList<string> reasons,
        MergeRecommendation recommendation,
        IReadOnlyList<ReviewFinding> findings,
        [NotNullWhen(true)] out ReviewVerdict? verdict,
        [NotNullWhen(false)] out string? problem)
    {
        verdict = null;
        problem = ProblemOf(approval, reasons, findings);
        if (problem is not null)
        {
            return false;
        }

        verdict = new ReviewVerdict(approval, [.. reasons], recommendation, [.. findings]);
        return true;
    }

    private static string? ProblemOf(
        ReviewApproval approval, IReadOnlyList<string> reasons, IReadOnlyList<ReviewFinding> findings)
    {
        if (approval == ReviewApproval.RequestChanges && reasons.Count == 0)
        {
            return "A request for changes needs at least one reason.";
        }

        if (reasons.Count > MaxItems || findings.Count > MaxItems)
        {
            return $"A verdict holds at most {MaxItems} reasons and {MaxItems} findings.";
        }

        foreach (var reason in reasons)
        {
            if (TextProblem(reason, "reason") is { } problem)
            {
                return problem;
            }
        }

        foreach (var finding in findings)
        {
            if (TextProblem(finding.Text, "finding text") is { } problem)
            {
                return problem;
            }

            if (finding.Path is { Length: 0 })
            {
                return "A finding path must not be empty.";
            }
        }

        return null;
    }

    private static string? TextProblem(string text, string what)
    {
        if (text.Length is 0 or > MaxTextLength)
        {
            return $"A {what} must have 1 to {MaxTextLength} characters.";
        }

        return null;
    }
}
