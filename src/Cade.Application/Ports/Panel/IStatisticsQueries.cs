using Cade.Application.Panel.Statistics;

namespace Cade.Application.Ports.Panel;

public interface IStatisticsQueries
{
    /// <summary>
    /// Every fact whose time is at or after since, read in one snapshot.
    /// The decided pull requests are the last twenty of all time.
    /// </summary>
    Task<StatisticsFacts> ReadAsync(DateTimeOffset since, CancellationToken ct);
}
