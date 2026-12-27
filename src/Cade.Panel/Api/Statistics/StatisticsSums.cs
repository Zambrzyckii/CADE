using Cade.Application.Panel.Statistics;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Runs;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Statistics.Periods;

namespace Cade.Panel.Api.Statistics;

internal static class StatisticsSums
{
    private static readonly string[] RoleOrder =
    [
        RoleWords.RoleOf(RunKind.Implement),
        RoleWords.ReviewerRole,
        RoleWords.PlannerRole,
        RoleWords.ChecksRole,
        RoleWords.RoleOf(RunKind.Sweep),
        RoleWords.TriageRole,
    ];

    public static StatisticsResponseDto Of(StatisticsPeriod period, StatisticsWindow window, StatisticsFacts facts)
    {
        var current = Between(facts, window.From, window.Until);
        var front = Between(facts, window.Before, window.From);
        var checks = ChecksBetween(facts.Runs, window.From, window.Until);

        return new StatisticsResponseDto(
            Period: StatisticsPeriodNames.Name(period),
            Slots: SlotsOf(window.Slots, current.Runs),
            Totals: TotalsOf(current),
            Before: TotalsOf(front),
            Roles: RolesOf(current.Runs, checks, current.Stages),
            Stages: StagesOf(current.Stages),
            PullRequests: PullRequestsOf(facts.Decided));
    }

    private static StatisticsFacts Between(StatisticsFacts facts, DateTimeOffset since, DateTimeOffset until) => facts with
    {
        Runs = [.. facts.Runs.Where(run => IsBetween(run.StartedAt, since, until))],
        Opened = [.. facts.Opened.Where(pullRequest => IsBetween(pullRequest.OpenedAt, since, until))],
        Answers = [.. facts.Answers.Where(wait => IsBetween(wait.Until, since, until))],
        Decisions = [.. facts.Decisions.Where(wait => IsBetween(wait.Until, since, until))],
        Stages = [.. facts.Stages.Where(stage => IsBetween(stage.StartedAt, since, until))],
    };

    private static CheckFact[] ChecksBetween(IReadOnlyList<RunFact> runs, DateTimeOffset since, DateTimeOffset until) =>
        [.. runs.Select(run => run.Check).OfType<CheckFact>().Where(check => IsBetween(check.VerifiedAt, since, until))];

    private static bool IsBetween(DateTimeOffset time, DateTimeOffset since, DateTimeOffset until) =>
        time >= since && time < until;

    private static List<SlotDto> SlotsOf(IReadOnlyList<DateTimeOffset> slots, IReadOnlyList<RunFact> runs)
    {
        var placed = runs.ToLookup(run => slots.Last(from => from <= run.StartedAt));
        return [.. slots.Select(from => SlotOf(from, [.. placed[from]]))];
    }

    private static SlotDto SlotOf(DateTimeOffset from, RunFact[] runs)
    {
        var wentWrong = WentWrongOf(runs);
        return new SlotDto(From: from, CostUsd: CostOf(runs), WentWell: runs.Length - wentWrong, WentWrong: wentWrong);
    }

    private static TotalsDto TotalsOf(StatisticsFacts facts) => new(
        CostUsd: CostOf(facts.Runs),
        Runs: facts.Runs.Count,
        WentWrong: WentWrongOf(facts.Runs),
        PullRequests: facts.Opened.Count,
        ToPullRequestMs: Median.Of(facts.Opened.Select(opened => opened.OpenedAt - opened.TaskCreatedAt)),
        AnswerWaitMs: Median.Of(facts.Answers.Select(wait => wait.Until - wait.From)),
        DecisionWaitMs: Median.Of(facts.Decisions.Select(wait => wait.Until - wait.From)));

    private static decimal CostOf(IReadOnlyList<RunFact> runs) => runs.Sum(run => run.CostUsd ?? 0);

    private static int WentWrongOf(IReadOnlyList<RunFact> runs) => runs.Count(run => run.Outcome.WentWrong);

    private static List<RoleSumDto> RolesOf(
        IReadOnlyList<RunFact> runs, CheckFact[] checks, IReadOnlyList<StageFact> stages)
    {
        var rows = runs.GroupBy(run => RoleWords.RoleOf(run.Kind)).Select(role => RoleSumOf(role.Key, [.. role])).ToList();
        if (checks.Length > 0)
        {
            rows.Add(ChecksSumOf(checks, stages));
        }

        return [.. rows.OrderBy(row => Array.IndexOf(RoleOrder, row.Role))];
    }

    private static RoleSumDto RoleSumOf(string role, RunFact[] runs) => new(
        Role: role,
        Runs: runs.Length,
        WentWrong: WentWrongOf(runs),
        MedianMs: Median.Of(runs.Select(run => run.Duration)),
        CostUsd: CostOf(runs));

    private static RoleSumDto ChecksSumOf(CheckFact[] checks, IReadOnlyList<StageFact> stages)
    {
        var verifying = stages.Where(stage => stage.State == TaskState.Verifying).Select(stage => stage.Duration);
        var failed = checks.Count(check => !check.Passed);
        return new RoleSumDto(
            Role: RoleWords.ChecksRole, Runs: checks.Length, WentWrong: failed, MedianMs: Median.Of(verifying), CostUsd: 0);
    }

    private static List<StageSumDto> StagesOf(IReadOnlyList<StageFact> stages)
    {
        List<StageSumDto> rows = [];
        foreach (var state in TaskStates.Leased)
        {
            TimeSpan[] times = [.. stages.Where(stage => stage.State == state).Select(stage => stage.Duration)];
            if (times.Length > 0)
            {
                rows.Add(StageSumOf(state, times));
            }
        }

        return rows;
    }

    private static StageSumDto StageSumOf(TaskState state, TimeSpan[] times) => new(
        State: TaskStateNames.Name(state),
        Times: times.Length,
        MedianMs: Median.Of(times).GetValueOrDefault(),
        TotalMs: times.Sum(time => (long)time.TotalMilliseconds));

    private static List<DecidedPullRequestDto> PullRequestsOf(IReadOnlyList<DecidedPullRequest> newestFirst) =>
        [.. newestFirst.Reverse().Select(pull => new DecidedPullRequestDto(pull.Number.Value, WordOf(pull.Decision)))];

    private static string WordOf(MergeDecision decision) => decision switch
    {
        MergeDecision.MergedAsIs => "as-is",
        MergeDecision.MergedAfterChanges => "changed",
        MergeDecision.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(decision), decision, "Unknown merge decision."),
    };
}
