using Cade.Application.Panel;
using Cade.Application.Runs.Events;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class LiveRunsTests
{
    private const int Attempt = 2;

    private static readonly RunId TaskRun = RunId.Parse("a-20261224101500");
    private static readonly RunId LaterRun = RunId.Parse("a-20261224101600-review-1");
    private static readonly RunId NightRun = RunId.Parse("b-20261224010000-sweep-1");
    private static readonly TaskId Task = TaskId.Parse("a");
    private static readonly JobKey Job = new(17);
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 10, 15, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("all holds", RunLiveness.Live)]
    [InlineData("the run has a row", RunLiveness.Ended)]
    [InlineData("the lease has expired", RunLiveness.Interrupted)]
    [InlineData("the task is on a later attempt", RunLiveness.Interrupted)]
    [InlineData("a later run of the attempt exists", RunLiveness.Interrupted)]
    [InlineData("the task is not active", RunLiveness.Interrupted)]
    [InlineData("the start is missing", RunLiveness.Interrupted)]
    [InlineData("a night inside its window", RunLiveness.Live)]
    [InlineData("a night after its window and the limit", RunLiveness.Interrupted)]
    [InlineData("a night with an outcome and no row", RunLiveness.Interrupted)]
    public void Postgres_decides_what_is_live(string situation, RunLiveness expected)
    {
        var run = TaskRunOf(TaskRun, Start);
        List<RunSummary> held = [run];
        var ended = new HashSet<RunId>();
        List<ActiveTaskRow> active = [ActiveTask(Attempt, hasLiveLease: true)];
        List<NightRow> nights = [];
        switch (situation)
        {
            case "all holds":
                break;
            case "the run has a row":
                ended.Add(TaskRun);
                break;
            case "the lease has expired":
                active = [ActiveTask(Attempt, hasLiveLease: false)];
                break;
            case "the task is on a later attempt":
                active = [ActiveTask(Attempt + 1, hasLiveLease: true)];
                break;
            case "a later run of the attempt exists":
                held.Add(TaskRunOf(LaterRun, Start.AddMinutes(1)));
                break;
            case "the task is not active":
                active = [];
                break;
            case "the start is missing":
                run = run with { Started = null };
                held = [run];
                break;
            case "a night inside its window":
                (run, held, active, nights) = NightSituation(outcome: null, isWindowOver: false);
                break;
            case "a night after its window and the limit":
                (run, held, active, nights) = NightSituation(outcome: null, isWindowOver: true);
                break;
            case "a night with an outcome and no row":
                (run, held, active, nights) = NightSituation(outcome: JobOutcome.Failed, isWindowOver: false);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(situation), situation, "Unknown situation.");
        }

        Assert.Equal(expected, LiveRuns.Of(run, held, ended, active, nights));
    }

    private static RunSummary TaskRunOf(RunId run, DateTimeOffset at) =>
        SummaryOf(run, at, new RunEventContent.TaskRunStarted(RunKind.Implement, "model", Task, Attempt));

    private static (RunSummary, List<RunSummary>, List<ActiveTaskRow>, List<NightRow>) NightSituation(
        JobOutcome? outcome, bool isWindowOver)
    {
        var run = SummaryOf(NightRun, Start, new RunEventContent.JobRunStarted(RunKind.Sweep, "model", Job));
        var night = new NightRow(
            Job: Job, Repository: RepositoryId.Parse("test/sample"), Night: new DateOnly(2026, 12, 24), WindowStart: Start,
            WindowEnd: Start.AddHours(1), Outcome: outcome, Progress: JobProgress.None, Reason: null, RunsStarted: 1,
            CostUsd: 0, FinishedAt: null, IsWindowOver: isWindowOver, Runs: [], Findings: []);
        return (run, [run], [], [night]);
    }

    private static RunSummary SummaryOf(RunId run, DateTimeOffset at, RunEventContent content)
    {
        var started = new RunEvent(run, 1, at, TraceParent: null, content);
        return new RunSummary(Run: run, Started: started, Newest: started, Held: 1, HasGaps: false, IsFinished: false);
    }

    private static ActiveTaskRow ActiveTask(int attempt, bool hasLiveLease) => new(
        Key: new TaskKey(1), Id: Task, Repository: RepositoryId.Parse("test/sample"), Title: "A", Issue: null,
        State: TaskState.Running, Attempt: attempt, StateSince: Start, HasLiveLease: hasLiveLease);
}
