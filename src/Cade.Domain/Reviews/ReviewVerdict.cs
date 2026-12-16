using Cade.Domain.Errors;

namespace Cade.Domain.Reviews;

public sealed record ReviewVerdict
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

    public static ReviewVerdict Create(
        ReviewApproval approval,
        IReadOnlyList<string> reasons,
        MergeRecommendation recommendation,
        IReadOnlyList<ReviewFinding> findings)
    {
        if (approval == ReviewApproval.RequestChanges && reasons.Count == 0)
        {
            throw new InvalidInputException("A request for changes needs at least one reason.");
        }

        if (reasons.Count > MaxItems || findings.Count > MaxItems)
        {
            throw new InvalidInputException($"A verdict holds at most {MaxItems} reasons and {MaxItems} findings.");
        }

        foreach (var reason in reasons)
        {
            RequireText(reason, "reason");
        }

        foreach (var finding in findings)
        {
            RequireText(finding.Text, "finding text");
            if (finding.Path is { Length: 0 })
            {
                throw new InvalidInputException("A finding path must not be empty.");
            }
        }

        return new ReviewVerdict(approval, [.. reasons], recommendation, [.. findings]);
    }

    private static void RequireText(string text, string what)
    {
        if (text.Length is 0 or > MaxTextLength)
        {
            throw new InvalidInputException($"A {what} must have 1 to {MaxTextLength} characters.");
        }
    }
}
