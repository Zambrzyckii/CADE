using Cade.Application.Panel.LiveView;
using Cade.Application.Panel.Timelines;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Domain.Tasks;
using Cade.Panel.Api.Commands;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Settings;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Tasks;

internal static class TasksEndpoints
{
    public const int TasksListed = 500;

    public static async Task<TasksResponseDto> TasksAsync(IPanelQueries queries, CancellationToken ct)
    {
        var tasks = await queries.ListTasksAsync(TasksListed, ct);
        return new TasksResponseDto([.. tasks.Select(TaskLineDto.For)]);
    }

    public static async Task<IResult> TaskAsync(
        long key, IPanelQueries queries, ISpanQueries spanQueries, ICommandQueries commandQueries, RunEventLog log,
        IOptions<PanelOptions> options, IRoleSettingsStore store, TimeProvider time, CancellationToken ct)
    {
        var runLimit = await NightRunLimit.ReadAsync(options, store, ct);
        var held = await HeldRuns.ReadAsync(queries, log, runLimit, nightsListed: 1, ct);

        if (await queries.FindTaskAsync(new TaskKey(key), ct) is not { } detail)
        {
            return Results.NotFound();
        }

        var reference = TaskRefDto.For(detail.Task);
        var withRow = detail.Runs.Select(row => row.Id.Value).ToHashSet();
        var unfinished = held.LinesWithoutRow(task => task == detail.Task.Id ? reference : null)
            .Where(line => line.Task is not null && !withRow.Contains(line.Id));

        var search = new SpanSearch(Runs: [.. detail.Runs.Select(row => row.Id)], Task: detail.Task.Id, Nights: []);
        var spans = await spanQueries.ListTracesAsync(search, ct);

        var sent = await commandQueries.LastSentAsync([detail.Task.Key], ct);
        var notes = await commandQueries.ListNotesAsync(detail.Task.Key, ct);
        var now = time.GetUtcNow();

        var answer = new TaskResponseDto(
            Line: TaskLineDto.For(detail.Task),
            Spec: detail.Spec,
            Attempts: AttemptDto.ListFor(detail, unfinished, spans, now),
            Commands: CommandOffer.Of(detail.Task, sent.GetValueOrDefault(detail.Task.Key), now),
            Notes: ConversationNotes.Of(notes, detail.Runs),
            PullRequestText: detail.PullRequestText);
        return Results.Ok(answer);
    }
}
