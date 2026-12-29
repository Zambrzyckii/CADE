using Cade.Application.Panel.LiveView;
using Cade.Application.Panel.Timelines;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Settings;
using Cade.Panel.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Panel.Api.Nights;

internal static class NightsEndpoints
{
    public const int NightsListed = 14;

    /// <summary>
    /// The nights are read a second time after <see cref="HeldRuns.ReadAsync"/>, which states the reason.
    /// <see cref="HeldRuns.LinesWithoutRow"/> is given no task, because a night lists runs of its job, which name no task.
    /// </summary>
    public static async Task<NightsResponseDto> NightsAsync(
        IPanelQueries queries, ISpanQueries spanQueries, RunEventLog log, IOptions<PanelOptions> options,
        IRoleSettingsStore store, TimeProvider time, CancellationToken ct)
    {
        var runLimit = await NightRunLimit.ReadAsync(options, store, ct);
        var held = await HeldRuns.ReadAsync(queries, log, runLimit, NightsListed, ct);

        var nights = await queries.ListNightsAsync(NightsListed, runLimit, ct);
        var withRow = nights.SelectMany(night => night.Runs).Select(row => row.Id.Value).ToHashSet();

        RunLineDto[] unfinished = [.. held.LinesWithoutRow(_ => null).Where(line => !withRow.Contains(line.Id))];

        var search = new SpanSearch(
            Runs: [.. nights.SelectMany(night => night.Runs).Select(row => row.Id)],
            Task: null,
            Nights: [.. nights.Select(night => night.Night).Distinct()]);
        var spans = await spanQueries.ListTracesAsync(search, ct);
        var now = time.GetUtcNow();

        return new NightsResponseDto(
        [
            .. nights.Select(night => NightDto.For(
                night, held.LiveRunOf(night.Job) is { } run && !withRow.Contains(run.Id) ? run : null, unfinished, spans, now)),
        ]);
    }
}
