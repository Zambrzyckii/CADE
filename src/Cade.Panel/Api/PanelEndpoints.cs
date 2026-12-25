using Cade.Application.Panel;
using Cade.Application.Ports;
using Cade.Application.Runs.Events;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api;

internal static class PanelEndpoints
{
    public const int TasksListed = 500;

    private const int NightsListed = 14;
    private static readonly TimeSpan RunsListed = TimeSpan.FromDays(7);

    public static void MapPanelApi(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/now", NowAsync);
        routes.MapGet("/api/decisions", DecisionsAsync);
        routes.MapGet("/api/agents", AgentsAsync);
        routes.MapGet("/api/nights", NightsAsync);
        routes.MapGet("/api/tasks", TasksAsync);
        routes.MapGet("/api/tasks/{key:long}", TaskAsync);
        routes.MapGet("/api/runs/{id}", RunAsync);
    }

    /// <summary>Null for a text that is no run id.</summary>
    public static RunId? RunIdOf(string? text)
    {
        if (text is null)
        {
            return null;
        }

        try
        {
            return RunId.Parse(text);
        }
        catch (InvalidInputException)
        {
            return null;
        }
    }

    private static async Task<NowResponseDto> NowAsync(
        IPanelQueries queries, RunEventLog log, IRunEventSource source, IOptions<PanelOptions> options, CancellationToken ct)
    {
        var held = await HeldRuns.ReadAsync(queries, log, RunLimitOf(options), nightsListed: 1, ct);
        var waiting = await queries.ListWaitingAsync(ct);
        return new NowResponseDto(
            LiveEvents: source.IsReachable,
            BrokerConfigured: source.IsConfigured,
            OnTheLine: [.. held.Active.Select(task => ActiveTaskDto.For(task, held.LiveRunOf(task.Id)))],
            Waiting: waiting.Count,
            LastNights: [.. held.Nights.Select(night => NightLineDto.For(night, held.LiveRunOf(night.Job)))]);
    }

    private static async Task<DecisionsResponseDto> DecisionsAsync(IPanelQueries queries, CancellationToken ct)
    {
        var waiting = await queries.ListWaitingAsync(ct);
        return new DecisionsResponseDto([.. waiting.Select(CardDto.For)]);
    }

    private static async Task<AgentsResponseDto> AgentsAsync(
        IPanelQueries queries, RunEventLog log, IOptions<PanelOptions> options, TimeProvider time, CancellationToken ct)
    {
        var held = await HeldRuns.ReadAsync(queries, log, RunLimitOf(options), nightsListed: 1, ct);
        var since = time.GetUtcNow() - RunsListed;

        var rows = await queries.ListRunsAsync(since, ct);
        var taskRefs = await held.TaskRefsAsync(queries, ct);
        var withRow = rows.Select(row => row.Id.Value).ToHashSet();
        var unfinished = held.LinesWithoutRow(taskRefs)
            .Where(line => line.StartedAt >= since && !withRow.Contains(line.Id));
        return AgentsResponseDto.For(
            rows.Select(RunLineDto.LinesOf).Concat(unfinished.Select(line => (IReadOnlyList<RunLineDto>)[line])));
    }

    /// <summary>
    /// The lines without a row get no task, because a night shows only the runs of its job and a run of a job names no task.
    /// The nights are read a second time after <see cref="HeldRuns.ReadAsync"/>, which states the reason.
    /// The live run of a night is dropped when that second read holds its row, because it ended between the two reads.
    /// </summary>
    private static async Task<NightsResponseDto> NightsAsync(
        IPanelQueries queries, RunEventLog log, IOptions<PanelOptions> options, CancellationToken ct)
    {
        var held = await HeldRuns.ReadAsync(queries, log, RunLimitOf(options), NightsListed, ct);

        var nights = await queries.ListNightsAsync(NightsListed, RunLimitOf(options), ct);
        var withRow = nights.SelectMany(night => night.Runs).Select(row => row.Id.Value).ToHashSet();

        RunLineDto[] unfinished = [.. held.LinesWithoutRow(_ => null).Where(line => !withRow.Contains(line.Id))];

        return new NightsResponseDto(
        [
            .. nights.Select(night => NightDto.For(
                night, held.LiveRunOf(night.Job) is { } run && !withRow.Contains(run.Id) ? run : null, unfinished)),
        ]);
    }

    private static async Task<TasksResponseDto> TasksAsync(IPanelQueries queries, CancellationToken ct)
    {
        var tasks = await queries.ListTasksAsync(TasksListed, ct);
        return new TasksResponseDto([.. tasks.Select(TaskLineDto.For)]);
    }

    private static async Task<IResult> TaskAsync(
        long key, IPanelQueries queries, RunEventLog log, IOptions<PanelOptions> options, CancellationToken ct)
    {
        var held = await HeldRuns.ReadAsync(queries, log, RunLimitOf(options), nightsListed: 1, ct);

        if (await queries.FindTaskAsync(new TaskKey(key), ct) is not { } detail)
        {
            return Results.NotFound();
        }

        var reference = TaskRefDto.For(detail.Task);
        var withRow = detail.Runs.Select(row => row.Id.Value).ToHashSet();
        var unfinished = held.LinesWithoutRow(task => task == detail.Task.Id ? reference : null)
            .Where(line => line.Task is not null && !withRow.Contains(line.Id));
        return Results.Ok(new TaskResponseDto(
            Line: TaskLineDto.For(detail.Task), Spec: detail.Spec, Attempts: AttemptDto.ListFor(detail, unfinished)));
    }

    /// <summary>
    /// The held runs come with all the nights of the page.
    /// A run of an older job without a row takes its repository from them.
    /// The log is read again for a run with a row, because the last event of a run that has just ended can arrive late.
    /// </summary>
    private static async Task<IResult> RunAsync(
        string id, IPanelQueries queries, RunEventLog log, IOptions<PanelOptions> options, CancellationToken ct)
    {
        if (RunIdOf(id) is not { } run)
        {
            return Results.NotFound();
        }

        var held = await HeldRuns.ReadAsync(queries, log, RunLimitOf(options), NightsListed, ct);
        if (await queries.FindRunAsync(run, ct) is { } row)
        {
            var summary = log.Runs().FirstOrDefault(newer => newer.Run == run);
            return Results.Ok(await ResponseOfRowAsync(queries, row, summary, ct));
        }

        return held.Find(run) is { } unfinished
            ? Results.Ok(await ResponseWithoutRowAsync(queries, held, unfinished, ct))
            : Results.NotFound();
    }

    /// <summary>
    /// <see cref="RunResponseDto.HasGaps"/> is also true when the last event is missing.
    /// The row says that the run has ended, so the events are not all of them.
    /// </summary>
    private static async Task<RunResponseDto> ResponseOfRowAsync(
        IPanelQueries queries, RunRow row, RunSummary? summary, CancellationToken ct)
    {
        var detail = row.Task is { } key ? await queries.FindTaskAsync(key, ct) : null;
        return new RunResponseDto(
            Line: RunLineDto.LinesOf(row)[0],
            Task: detail is null ? null : TaskLineDto.For(detail.Task),
            Repository: row.Repository?.Value,
            RecordPath: row.RecordPath,
            EventsHeld: summary?.Held ?? 0,
            HasGaps: summary is not null && (summary.HasGaps || !summary.IsFinished));
    }

    private static async Task<RunResponseDto> ResponseWithoutRowAsync(
        IPanelQueries queries, HeldRuns held, RunSummary run, CancellationToken ct)
    {
        var task = run.Started?.Content is RunEventContent.TaskRunStarted start
            ? await FindTaskRowAsync(queries, held.Active, start.Task, ct)
            : null;
        var line = held.LineOf(run, task is null ? null : TaskRefDto.For(task));
        var repository = task?.Repository ?? held.Nights.FirstOrDefault(night => night.Job.Value == line.Job)?.Repository;
        return new RunResponseDto(
            Line: line,
            Task: task is null ? null : TaskLineDto.For(task),
            Repository: repository?.Value,
            RecordPath: null,
            EventsHeld: run.Held,
            HasGaps: run.HasGaps);
    }

    /// <summary>
    /// An event names a task by its id, and the port finds one by its key.
    /// Only an active task gives its key, so any other task is looked up in the list of tasks.
    /// </summary>
    private static async Task<TaskRow?> FindTaskRowAsync(
        IPanelQueries queries, IReadOnlyList<ActiveTaskRow> active, TaskId task, CancellationToken ct) =>
        active.FirstOrDefault(row => row.Id == task) is { } found
            ? (await queries.FindTaskAsync(found.Key, ct))?.Task
            : (await queries.ListTasksAsync(TasksListed, ct)).FirstOrDefault(row => row.Id == task);

    private static TimeSpan RunLimitOf(IOptions<PanelOptions> options) =>
        TimeSpan.FromSeconds(options.Value.NightRunLimitSeconds);
}
