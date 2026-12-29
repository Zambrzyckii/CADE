using Cade.Application.Panel;
using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Events;
using Cade.Domain.Errors;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using Cade.Panel.Api.Nights;
using Cade.Panel.Api.Settings;
using Cade.Panel.Api.Tasks;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Runs;

internal static class RunsEndpoints
{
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

    /// <summary>
    /// The held runs come with all the nights of the page.
    /// A run of an older job without a row takes its repository from them.
    /// The log is read again for a run with a row, because the last event of a run that has just ended can arrive late.
    /// </summary>
    public static async Task<IResult> RunAsync(
        string id, IPanelQueries queries, RunEventLog log, IOptions<PanelOptions> options, IRoleSettingsStore store,
        CancellationToken ct)
    {
        if (RunIdOf(id) is not { } run)
        {
            return Results.NotFound();
        }

        var runLimit = await NightRunLimit.ReadAsync(options, store, ct);
        var held = await HeldRuns.ReadAsync(queries, log, runLimit, NightsEndpoints.NightsListed, ct);
        if (await queries.FindRunAsync(run, ct) is { } row)
        {
            var summary = log.Runs().FirstOrDefault(newer => newer.Run == run);
            return Results.Ok(await ResponseOfRowAsync(queries, row, summary, ct));
        }

        return held.Find(run) is { } unfinished
            ? Results.Ok(await ResponseWithoutRowAsync(queries, held, unfinished, ct))
            : Results.NotFound();
    }

    private static async Task<RunResponseDto> ResponseOfRowAsync(
        IPanelQueries queries, RunRow row, RunSummary? summary, CancellationToken ct)
    {
        var detail = row.Task is { } key ? await queries.FindTaskAsync(key, ct) : null;
        return new RunResponseDto(
            Line: RunLines.LinesOf(row)[0],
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

    private static async Task<TaskRow?> FindTaskRowAsync(
        IPanelQueries queries, IReadOnlyList<ActiveTaskRow> active, TaskId task, CancellationToken ct) =>
        active.FirstOrDefault(row => row.Id == task) is { } found
            ? (await queries.FindTaskAsync(found.Key, ct))?.Task
            : (await queries.ListTasksAsync(TasksEndpoints.TasksListed, ct)).FirstOrDefault(row => row.Id == task);
}
