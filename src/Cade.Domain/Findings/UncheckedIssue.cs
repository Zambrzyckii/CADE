using Cade.Domain.Tasks;

namespace Cade.Domain.Findings;

public sealed record UncheckedIssue(
    string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope);
