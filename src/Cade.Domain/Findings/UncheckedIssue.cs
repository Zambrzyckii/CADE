using Cade.Domain.Tasks;

namespace Cade.Domain.Findings;

// The fields of an IssueBody before anything read the title.
public sealed record UncheckedIssue(
    string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope);
