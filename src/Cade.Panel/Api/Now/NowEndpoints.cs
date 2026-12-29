using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Panel.Api.Nights;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Settings;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Now;

internal static class NowEndpoints
{
    public static async Task<NowResponseDto> NowAsync(
        IPanelQueries queries, RunEventLog log, IRunEventSource source, IOptions<PanelOptions> options,
        IRoleSettingsStore store, CancellationToken ct)
    {
        var runLimit = await NightRunLimit.ReadAsync(options, store, ct);
        var held = await HeldRuns.ReadAsync(queries, log, runLimit, nightsListed: 1, ct);
        var waiting = await queries.ListWaitingAsync(ct);
        return new NowResponseDto(
            LiveEvents: source.IsReachable,
            BrokerConfigured: source.IsConfigured,
            OnTheLine: [.. held.Active.Select(task => ActiveTaskDto.For(task, held.LiveRunOf(task.Id)))],
            Waiting: waiting.Count,
            LastNights: [.. held.Nights.Select(night => NightLineDto.For(night, held.LiveRunOf(night.Job)))]);
    }
}
