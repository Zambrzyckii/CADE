using Cade.Application.Panel;
using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
using Cade.Application.Runs.Events;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Panel.Api.Tasks;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Runs;

internal sealed class HeldRuns(
    RunEventLog log, IReadOnlyList<RunSummary> runs, IReadOnlyList<ActiveTaskRow> active, IReadOnlyList<NightRow> nights,
    IReadOnlySet<RunId> ended)
{
    public IReadOnlyList<ActiveTaskRow> Active => active;

    public IReadOnlyList<NightRow> Nights => nights;

    /// <summary>
    /// The log is read first and the rows of its runs last, so that a run that ended in between is not taken for a live one.
    /// Read rows of runs only after this call, so that a run that ends in between has its row there and is not lost.
    /// </summary>
    public static async Task<HeldRuns> ReadAsync(
        IPanelQueries queries, RunEventLog log, TimeSpan runLimit, int nightsListed, CancellationToken ct)
    {
        var runs = log.Runs();
        var active = await queries.ListActiveAsync(ct);
        var nights = await queries.ListNightsAsync(nightsListed, runLimit, ct);
        var ended = await queries.EndedAmongAsync([.. runs.Select(run => run.Run)], ct);
        return new HeldRuns(log, runs, active, nights, ended);
    }

    public static TimeSpan RunLimitOf(IOptions<PanelOptions> options) =>
        TimeSpan.FromSeconds(options.Value.NightRunLimitSeconds);

    public RunSummary? Find(RunId run) => runs.FirstOrDefault(summary => summary.Run == run);

    public LiveRunDto? LiveRunOf(TaskId task) =>
        LiveRunWhere(content => content is RunEventContent.TaskRunStarted start && start.Task == task);

    public LiveRunDto? LiveRunOf(JobKey job) =>
        LiveRunWhere(content => content is RunEventContent.JobRunStarted start && start.Job == job);

    public async Task<Func<TaskId, TaskRefDto?>> TaskRefsAsync(IPanelQueries queries, CancellationToken ct)
    {
        var refs = active.ToDictionary(task => task.Id, TaskRefDto.For);
        if (WithoutRow().Select(TaskOf).OfType<TaskId>().Any(task => !refs.ContainsKey(task)))
        {
            foreach (var task in await queries.ListTasksAsync(TasksEndpoints.TasksListed, ct))
            {
                refs.TryAdd(task.Id, TaskRefDto.For(task));
            }
        }

        return refs.GetValueOrDefault;
    }

    public IEnumerable<RunLineDto> LinesWithoutRow(Func<TaskId, TaskRefDto?> taskRefs) =>
        WithoutRow().Select(run => LineOf(run, TaskOf(run) is { } task ? taskRefs(task) : null));

    public RunLineDto LineOf(RunSummary run, TaskRefDto? task) =>
        RunLines.For(run: run, isLive: IsLive(run), task: task, startedAt: StartedAtOf(run));

    private LiveRunDto? LiveRunWhere(Func<RunEventContent, bool> matches) => LiveRunDto.For(runs
        .Where(run => run.Started is { } start && matches(start.Content) && IsLive(run))
        .MaxBy(run => run.Started!.At));

    private IEnumerable<RunSummary> WithoutRow() => runs.Where(run => !ended.Contains(run.Run));

    private static TaskId? TaskOf(RunSummary run) =>
        run.Started?.Content is RunEventContent.TaskRunStarted start ? start.Task : null;

    private bool IsLive(RunSummary run) => LiveRuns.Of(run, runs, ended, active, nights) == RunLiveness.Live;

    private DateTimeOffset StartedAtOf(RunSummary run) =>
        run.Started?.At ?? (log.EventsOf(run.Run) is [var first, ..] ? first.At : run.Newest.At);
}
