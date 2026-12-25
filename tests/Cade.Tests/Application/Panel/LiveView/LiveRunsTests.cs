using Cade.Application.Panel;
using Cade.Application.Panel.LiveView;
using Cade.Application.Runs.Events;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Application.Panel.LiveView;

public sealed class LiveRunsTests
{
    private const int Attempt = 2;

    private static readonly RunId TaskRun = RunId.Parse("a-20261224101500");
    private static readonly RunId LaterRun = RunId.Parse("a-20261224101600-review-1");
    private static readonly RunId RunOfAnotherAttempt = RunId.Parse("a-20261224101700-fix-1");
    private static readonly RunId RunOfAnotherTask = RunId.Parse("c-20261224101700");
    private static readonly RunId NightRun = RunId.Parse("b-20261224010000-sweep-1");
    private static readonly TaskId Task = TaskId.Parse("a");
    private static readonly TaskId OtherTask = TaskId.Parse("c");
    private static readonly JobKey Job = new(17);
    private static readonly JobKey OtherJob = new(18);
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 10, 15, 0, TimeSpan.Zero);

    /// <summary>The rows of other runs, tasks and nights in every case make each part of a match needed.</summary>
    [Theory]
    [InlineData("all holds", RunLiveness.Live)]
    [InlineData("the run has a row", RunLiveness.Ended)]
    [InlineData("the lease has expired", RunLiveness.Interrupted)]
    [InlineData("the task is on a later attempt", RunLiveness.Interrupted)]
    [InlineData("a later run of the attempt exists", RunLiveness.Interrupted)]
    [InlineData("the task is not active", RunLiveness.Interrupted)]
    [InlineData("the task is not in a leased state", RunLiveness.Interrupted)]
    [InlineData("the start is missing", RunLiveness.Interrupted)]
    [InlineData("a night inside its window", RunLiveness.Live)]
    [InlineData("a night after its window and the limit", RunLiveness.Interrupted)]
    [InlineData("a night with an outcome and no row", RunLiveness.Interrupted)]
    public void Postgres_decides_what_is_live(string situation, RunLiveness expected)
    {
        var run = TaskRunOf(TaskRun, Task, Attempt, Start);
        var ended = new HashSet<RunId>();
        ActiveTaskRow? own = ActiveTask(Task, Attempt);
        NightRow? night = null;
        List<RunSummary> later = [];
        switch (situation)
        {
            case "all holds":
                break;
            case "the run has a row":
                ended.Add(TaskRun);
                break;
            case "the lease has expired":
                own = own with { HasLiveLease = false };
                break;
            case "the task is on a later attempt":
                own = own with { Attempt = Attempt + 1 };
                break;
            case "a later run of the attempt exists":
                later = [TaskRunOf(LaterRun, Task, Attempt, Start.AddMinutes(1))];
                break;
            case "the task is not active":
                own = null;
                break;
            case "the task is not in a leased state":
                own = own with { State = TaskState.Delivering };
                break;
            case "the start is missing":
                run = run with { Started = null };
                break;
            case "a night inside its window":
                (run, night) = NightSituation(outcome: null, isWindowOver: false);
                break;
            case "a night after its window and the limit":
                (run, night) = NightSituation(outcome: null, isWindowOver: true);
                break;
            case "a night with an outcome and no row":
                (run, night) = NightSituation(outcome: JobOutcome.Failed, isWindowOver: false);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(situation), situation, "Unknown situation.");
        }

        List<RunSummary> held =
        [
            run,
            TaskRunOf(RunOfAnotherTask, OtherTask, Attempt, Start.AddMinutes(1)),
            TaskRunOf(RunOfAnotherAttempt, Task, Attempt + 1, Start.AddMinutes(1)),
            .. later,
        ];
        List<ActiveTaskRow> active = [ActiveTask(OtherTask, Attempt)];
        if (own is not null)
        {
            active.Add(own);
        }

        List<NightRow> nights = [NightOf(OtherJob, outcome: null, isWindowOver: false)];
        if (night is not null)
        {
            nights.Add(night);
        }

        Assert.Equal(expected, LiveRuns.Of(run, held, ended, active, nights));
    }

    private static RunSummary TaskRunOf(RunId run, TaskId task, int attempt, DateTimeOffset at) =>
        SummaryOf(run, at, new RunEventContent.TaskRunStarted(RunKind.Implement, "model", task, attempt));

    private static (RunSummary, NightRow) NightSituation(JobOutcome? outcome, bool isWindowOver) =>
        (SummaryOf(NightRun, Start, new RunEventContent.JobRunStarted(RunKind.Sweep, "model", Job)),
            NightOf(Job, outcome, isWindowOver));

    private static NightRow NightOf(JobKey job, JobOutcome? outcome, bool isWindowOver) => new(
        Job: job, Repository: RepositoryId.Parse("test/sample"), Night: new DateOnly(2026, 12, 24), WindowStart: Start,
        WindowEnd: Start.AddHours(1), Outcome: outcome, Progress: JobProgress.None, Reason: null, RunsStarted: 1,
        CostUsd: 0, FinishedAt: null, IsWindowOver: isWindowOver, Runs: [], Findings: []);

    private static RunSummary SummaryOf(RunId run, DateTimeOffset at, RunEventContent content)
    {
        var started = new RunEvent(run, 1, at, TraceParent: null, content);
        return new RunSummary(Run: run, Started: started, Newest: started, Held: 1, HasGaps: false, IsFinished: false);
    }

    private static ActiveTaskRow ActiveTask(TaskId id, int attempt) => new(
        Key: new TaskKey(1), Id: id, Repository: RepositoryId.Parse("test/sample"), Title: "A", Issue: null,
        Kind: TaskKind.Chore, State: TaskState.Running, Attempt: attempt, StateSince: Start, HasLiveLease: true);
}
