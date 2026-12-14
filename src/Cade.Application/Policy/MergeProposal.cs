using Cade.Domain.Reviews;
using Cade.Domain.Runs;

namespace Cade.Application.Policy;

public sealed record MergeProposal(string Category, MergeRecommendation Recommendation, RunId ReviewRun);
