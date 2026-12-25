using Cade.Domain.Findings;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel;

public sealed record NightFinding(
    FindingKey Key, string Text, string? Path, string? Category, FindingVerdict? Verdict, string? VerdictReason,
    IssueNumber? Issue, IssueNumber? DuplicateOfIssue);
