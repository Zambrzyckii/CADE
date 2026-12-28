using Cade.Domain.Reviews;

namespace Cade.Application.Panel;

public sealed record OpenMergeDecision(
    string Category, MergeRecommendation? Proposal, DateTimeOffset? ProposedAt, IReadOnlyList<string> ReviewReasons,
    string? ReviewedHead);
