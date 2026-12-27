using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Panel.Statistics;

public sealed record DecidedPullRequest(PullRequestNumber Number, MergeDecision Decision, DateTimeOffset DecidedAt);
