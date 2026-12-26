using Cade.Domain.Reviews;

namespace Cade.Adapters.Postgres.Runs.Evidence;

internal sealed record VerdictDto(
    ReviewApproval Decision, string[]? Reasons, MergeRecommendation Recommendation, FindingDto[]? Findings);
