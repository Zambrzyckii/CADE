using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Settings;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Agents;

internal static class AgentsEndpoints
{
    private static readonly TimeSpan RunsListed = TimeSpan.FromDays(7);

    public static async Task<AgentsResponseDto> AgentsAsync(
        IPanelQueries queries, RunEventLog log, IOptions<PanelOptions> options, IRoleSettingsStore store, TimeProvider time,
        CancellationToken ct)
    {
        var runLimit = await NightRunLimit.ReadAsync(options, store, ct);
        var held = await HeldRuns.ReadAsync(queries, log, runLimit, nightsListed: 1, ct);
        var since = time.GetUtcNow() - RunsListed;

        var rows = await queries.ListRunsAsync(since, ct);
        var taskRefs = await held.TaskRefsAsync(queries, ct);
        var withRow = rows.Select(row => row.Id.Value).ToHashSet();
        var unfinished = held.LinesWithoutRow(taskRefs)
            .Where(line => line.StartedAt >= since && !withRow.Contains(line.Id));
        return AgentsResponseDto.For(
            rows.Select(RunLines.LinesOf).Concat(unfinished.Select(line => (IReadOnlyList<RunLineDto>)[line])));
    }
}
