using Cade.Domain.Findings;

namespace Cade.Adapters.Postgres.Runs.Evidence;

internal sealed record TriageItemDto(
    long Finding,
    FindingVerdict Verdict,
    string Reason,
    TriageIssueDto? Issue = null,
    long? DuplicateOfFinding = null,
    int? DuplicateOfIssue = null);
