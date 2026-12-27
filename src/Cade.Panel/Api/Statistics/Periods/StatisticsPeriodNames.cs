using Cade.Domain;

namespace Cade.Panel.Api.Statistics.Periods;

internal static class StatisticsPeriodNames
{
    private static readonly EnumNames<StatisticsPeriod> Table = new(new Dictionary<StatisticsPeriod, string>
    {
        [StatisticsPeriod.Today] = "today",
        [StatisticsPeriod.Week] = "week",
        [StatisticsPeriod.Month] = "month",
    });

    public static string Name(StatisticsPeriod period) => Table.Name(period);

    public static StatisticsPeriod Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out StatisticsPeriod period) => Table.TryParse(name, out period);
}
