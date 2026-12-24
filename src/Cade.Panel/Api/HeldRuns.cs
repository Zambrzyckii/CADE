using Cade.Application.Panel;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Panel.Api;

// The runs that the log holds, judged against Postgres, see LiveRuns.
internal sealed class HeldRuns(
    RunEventLog log, IReadOnlyList<RunSummary> runs, IReadOnlyList<ActiveTaskRow> active, IReadOnlyList<NightRow> nights,
    IReadOnlySet<RunId> ended)
{
    public IReadOnlyList<ActiveTaskRow> Active => active;

    public IReadOnlyList<NightRow> Nights => nights;

    // The order matters. The log is read first and the rows of its runs last, so a run that has ended in between is not live.
    public static async Task<HeldRuns> ReadAsync(
        IPanelQueries queries, RunEventLog log, TimeSpan runLimit, int nightsListed, CancellationToken ct)
    {
        var runs = log.Runs();
        var active = await queries.ListActiveAsync(ct);
        var nights = await queries.ListNightsAsync(nightsListed, runLimit, ct);
        var ended = await queries.EndedAmongAsync([.. runs.Select(run => run.Run)], ct);
        return new HeldRuns(log, runs, active, nights, ended);
    }

    public RunSummary? Find(RunId run) => runs.FirstOrDefault(summary => summary.Run == run);

    public LiveRunDto? LiveRunOf(TaskId task) =>
        LiveRunWhere(content => content is RunEventContent.TaskRunStarted start && start.Task == task);

    public LiveRunDto? LiveRunOf(JobKey job) =>
        LiveRunWhere(content => content is RunEventContent.JobRunStarted start && start.Job == job);

    // The task of a run without a row, by the id in its start. Only a task that is not active needs the long list.
    public async Task<Func<TaskId, TaskRefDto?>> TaskRefsAsync(IPanelQueries queries, CancellationToken ct)
    {
        var refs = active.ToDictionary(task => task.Id, TaskRefDto.For);
        if (WithoutRow().Select(TaskOf).OfType<TaskId>().Any(task => !refs.ContainsKey(task)))
        {
            foreach (var task in await queries.ListTasksAsync(PanelEndpoints.TasksListed, ct))
            {
                refs.TryAdd(task.Id, TaskRefDto.For(task));
            }
        }

        return refs.GetValueOrDefault;
    }

    public IEnumerable<RunLineDto> LinesWithoutRow(Func<TaskId, TaskRefDto?> taskRefs) =>
        WithoutRow().Select(run => LineOf(run, TaskOf(run) is { } task ? taskRefs(task) : null));

    public RunLineDto LineOf(RunSummary run, TaskRefDto? task) =>
        RunLineDto.For(run: run, isLive: IsLive(run), task: task, startedAt: StartedAtOf(run));

    private LiveRunDto? LiveRunWhere(Func<RunEventContent, bool> matches) => LiveRunDto.For(runs
        .Where(run => run.Started is { } start && matches(start.Content) && IsLive(run))
        .MaxBy(run => run.Started!.At));

    private IEnumerable<RunSummary> WithoutRow() => runs.Where(run => !ended.Contains(run.Run));

    private static TaskId? TaskOf(RunSummary run) =>
        run.Started?.Content is RunEventContent.TaskRunStarted start ? start.Task : null;

    private bool IsLive(RunSummary run) => LiveRuns.Of(run, runs, ended, active, nights) == RunLiveness.Live;

    // Without a start the first event that is held stands for it.
    private DateTimeOffset StartedAtOf(RunSummary run) =>
        run.Started?.At ?? (log.EventsOf(run.Run) is [var first, ..] ? first.At : run.Newest.At);
}
