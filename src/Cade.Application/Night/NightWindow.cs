using System.Globalization;

namespace Cade.Application.Night;

// Start belongs to the window and End does not. Night is the local date of the start, also after midnight.
public sealed record NightWindow(DateOnly Night, DateTimeOffset Start, DateTimeOffset End)
{
    internal const string TimeFormat = "HH:mm";

    /// <summary>
    /// Null when no window contains localNow.
    /// A window whose start is after its end crosses midnight, so the one that started yesterday can still be open.
    /// </summary>
    public static NightWindow? For(NightOptions options, DateTimeOffset localNow, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(localNow.DateTime);
        NightWindow[] candidates = [Of(options, today, zone), Of(options, today.AddDays(-1), zone)];

        return Array.Find(candidates, window => window.Start <= localNow && localNow < window.End);
    }

    internal static bool TryParseTime(string value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    private static NightWindow Of(NightOptions options, DateOnly night, TimeZoneInfo zone)
    {
        var start = ParseTime(options.WindowStart);
        var end = ParseTime(options.WindowEnd);
        return new NightWindow(
            Night: night,
            Start: At(night, start, zone),
            End: At(end > start ? night : night.AddDays(1), end, zone));
    }

    private static TimeOnly ParseTime(string value) =>
        TryParseTime(value, out var time)
            ? time
            : throw new InvalidOperationException($"'{value}' passed the validation and is no {TimeFormat} time.");

    /// <summary>
    /// Each end gets the offset of its own time, so a clock change between them moves neither.
    /// A time that the change skips becomes the first time after the gap.
    /// For a time that it repeats, GetUtcOffset gives the second one.
    /// </summary>
    private static DateTimeOffset At(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
