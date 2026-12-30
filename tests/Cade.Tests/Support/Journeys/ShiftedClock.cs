namespace Cade.Tests.Support.Journeys;

// The system time plus every move so far. Its local time zone is UTC on every machine.
internal sealed class ShiftedClock : TimeProvider
{
    private long _shiftTicks;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _shiftTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _shiftTicks, by.Ticks);
}
