namespace Cade.Panel.Api.Statistics.Periods;

/// <summary>
/// From is a midnight of the zone, and Before is the same number of whole days in front of it.
/// Slots are the hours of today, or the days of the week and the month.
/// </summary>
internal sealed record StatisticsWindow(
    DateTimeOffset Before, DateTimeOffset From, DateTimeOffset Until, IReadOnlyList<DateTimeOffset> Slots)
{
    public static StatisticsWindow For(StatisticsPeriod period, DateTimeOffset now, TimeZoneInfo zone)
    {
        var days = DaysOf(period);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var first = today.AddDays(1 - days);

        var before = StartOf(first.AddDays(-days), zone);
        var from = StartOf(first, zone);
        IReadOnlyList<DateTimeOffset> slots = period == StatisticsPeriod.Today
            ? HoursBetween(from, StartOf(today.AddDays(1), zone))
            : [.. Enumerable.Range(0, days).Select(day => StartOf(first.AddDays(day), zone))];

        return new StatisticsWindow(Before: before, From: from, Until: now.ToUniversalTime(), Slots: slots);
    }

    private static int DaysOf(StatisticsPeriod period) => period switch
    {
        StatisticsPeriod.Today => 1,
        StatisticsPeriod.Week => 7,
        StatisticsPeriod.Month => 30,
        _ => throw new ArgumentOutOfRangeException(nameof(period), period, "Unknown period."),
    };

    private static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(15);
        }

        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    private static List<DateTimeOffset> HoursBetween(DateTimeOffset from, DateTimeOffset end)
    {
        List<DateTimeOffset> hours = [];
        for (var hour = from; hour < end; hour = hour.AddHours(1))
        {
            hours.Add(hour);
        }

        return hours;
    }
}
