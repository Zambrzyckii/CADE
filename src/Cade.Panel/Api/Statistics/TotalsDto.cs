namespace Cade.Panel.Api.Statistics;

// A median is null when nothing was counted.
internal sealed record TotalsDto(
    decimal CostUsd, int Runs, int WentWrong, int PullRequests, long? ToPullRequestMs, long? AnswerWaitMs,
    long? DecisionWaitMs);
