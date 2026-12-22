using Cade.Domain.Repositories;

namespace Cade.Domain.Findings;

public sealed record UncheckedVerdict(
    FindingKey Finding,
    FindingVerdict Verdict,
    string Reason,
    UncheckedIssue? Issue,
    FindingKey? DuplicateOfFinding,
    IssueNumber? DuplicateOfIssue);
