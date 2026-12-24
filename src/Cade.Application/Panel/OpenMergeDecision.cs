using Cade.Domain.Reviews;

namespace Cade.Application.Panel;

// The schema allows a merge decision without a proposal. ReviewReasons are those of the verdict of the proposal run.
public sealed record OpenMergeDecision(
    string Category, MergeRecommendation? Proposal, DateTimeOffset? ProposedAt, IReadOnlyList<string> ReviewReasons);
