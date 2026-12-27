using Cade.Application.Ports.Panel;
using Cade.Panel.Api.Statistics.Periods;

namespace Cade.Panel.Api.Statistics;

internal static class StatisticsEndpoints
{
    public static async Task<IResult> StatisticsAsync(
        string period, string? zone, IStatisticsQueries queries, TimeProvider time, CancellationToken ct)
    {
        if (!StatisticsPeriodNames.TryParse(period, out var named))
        {
            return Results.NotFound();
        }

        var window = StatisticsWindow.For(named, time.GetUtcNow(), ZoneOf(zone));
        var facts = await queries.ReadAsync(window.Before, ct);
        return Results.Ok(StatisticsSums.Of(named, window, facts));
    }

    private static TimeZoneInfo ZoneOf(string? id) =>
        id is not null && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : TimeZoneInfo.Utc;
}
