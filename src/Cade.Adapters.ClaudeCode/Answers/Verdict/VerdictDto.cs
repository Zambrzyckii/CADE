using Cade.Domain.Reviews;

namespace Cade.Adapters.ClaudeCode.Answers.Verdict;

internal sealed record VerdictDto(
    ReviewApproval Decision, string[] Reasons, MergeRecommendation Recommendation, FindingDto[] Findings)
{
    /// <summary>Null for a null finding, because RespectNullableAnnotations does not reach the items of an array.</summary>
    public ReviewVerdict? ToVerdict()
    {
        if (Findings.Any(finding => finding is null))
        {
            return null;
        }

        return ReviewVerdict.TryCreate(
            approval: Decision, reasons: Reasons, recommendation: Recommendation,
            findings: [.. Findings.Select(finding => finding.ToFinding())], verdict: out var verdict, problem: out _)
            ? verdict
            : null;
    }
}
