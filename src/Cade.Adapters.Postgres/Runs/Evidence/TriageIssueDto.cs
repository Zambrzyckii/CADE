using Cade.Domain.Tasks;

namespace Cade.Adapters.Postgres.Runs.Evidence;

internal sealed record TriageIssueDto(
    string Title, string Goal, string AcceptanceCriteria, TaskKind Kind, string? Area, string? OutOfScope);
