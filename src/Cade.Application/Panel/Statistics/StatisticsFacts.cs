namespace Cade.Application.Panel.Statistics;

public sealed record StatisticsFacts(
    IReadOnlyList<RunFact> Runs, IReadOnlyList<OpenedPullRequest> Opened, IReadOnlyList<OwnerWait> Answers,
    IReadOnlyList<OwnerWait> Decisions, IReadOnlyList<DecidedPullRequest> Decided, IReadOnlyList<StageFact> Stages);
