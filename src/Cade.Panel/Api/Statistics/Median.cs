namespace Cade.Panel.Api.Statistics;

internal static class Median
{
    public static long? Of(IEnumerable<TimeSpan> times)
    {
        long[] sorted = [.. times.Select(time => (long)time.TotalMilliseconds).Order()];
        if (sorted.Length == 0)
        {
            return null;
        }

        var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
