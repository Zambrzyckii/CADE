using Cade.Domain.Findings.Triage;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode.Answers.Triage;

internal sealed record IssueDto(
    string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area = null, string? OutOfScope = null)
{
    public UncheckedIssue ToIssue() => new(
        Title: Title, Goal: Goal, AcceptanceCriteria: AcceptanceCriteria, Kind: Kind, Area: Area, OutOfScope: OutOfScope);
}
