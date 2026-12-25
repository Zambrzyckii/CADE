using Cade.Domain.Findings;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel;

/// <summary>
/// DuplicateOfIssue is the issue that the finding repeats.
/// For a duplicate of a finding it is the issue of that finding, or the issue that that finding repeats.
/// </summary>
public sealed record NightFinding(
    FindingKey Key, string Text, string? Path, string? Category, FindingVerdict? Verdict, string? VerdictReason,
    IssueNumber? Issue, IssueNumber? DuplicateOfIssue);
