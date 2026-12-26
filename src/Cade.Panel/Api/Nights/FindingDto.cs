using Cade.Application.Panel;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;

namespace Cade.Panel.Api.Nights;

internal sealed record FindingDto(
    long Key, string Text, string? Path, string? Category, string? Verdict, string? Reason, int? Issue, string? IssueUrl,
    int? DuplicateOf)
{
    public static FindingDto For(NightFinding finding, RepositoryId repository) => new(
        Key: finding.Key.Value,
        Text: finding.Text,
        Path: finding.Path,
        Category: finding.Category,
        Verdict: finding.Verdict is { } verdict ? FindingVerdictNames.Name(verdict) : null,
        Reason: finding.VerdictReason,
        Issue: finding.Issue?.Value,
        IssueUrl: GitHubLinks.IssueOf(repository, finding.Issue),
        DuplicateOf: finding.DuplicateOfIssue?.Value);
}
