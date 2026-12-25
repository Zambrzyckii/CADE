using Cade.Domain.Reviews;

namespace Cade.Application.Panel;

/// <summary>Proposal is null for a merge decision that was stored without one.</summary>
public sealed record OpenMergeDecision(
    string Category, MergeRecommendation? Proposal, DateTimeOffset? ProposedAt, IReadOnlyList<string> ReviewReasons);
