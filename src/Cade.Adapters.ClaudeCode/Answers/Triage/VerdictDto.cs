using Cade.Domain.Findings;
using Cade.Domain.Findings.Triage;
using Cade.Domain.Repositories;

namespace Cade.Adapters.ClaudeCode.Answers.Triage;

internal sealed record VerdictDto(
    long FindingId,
    FindingVerdict Verdict,
    string Reason,
    IssueDto? Issue = null,
    long? DuplicateOfFindingId = null,
    int? DuplicateOfIssue = null)
{
    public UncheckedVerdict ToVerdict() => new(
        Finding: new FindingKey(FindingId),
        Verdict: Verdict,
        Reason: Reason,
        Issue: Issue?.ToIssue(),
        DuplicateOfFinding: DuplicateOfFindingId is { } finding ? new FindingKey(finding) : null,
        DuplicateOfIssue: DuplicateOfIssue is { } issue ? new IssueNumber(issue) : null);
}
