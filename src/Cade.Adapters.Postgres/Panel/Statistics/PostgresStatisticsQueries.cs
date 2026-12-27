using Cade.Adapters.Postgres.Connection;
using Cade.Application.Panel.Statistics;
using Cade.Application.Ports.Panel;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel.Statistics;

internal sealed class PostgresStatisticsQueries(NpgsqlDataSource db) : IStatisticsQueries
{
    public async Task<StatisticsFacts> ReadAsync(DateTimeOffset since, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var snapshot = await connection.BeginSnapshotAsync(ct);

        var runs = await StatisticsSql.RunsAsync(connection, snapshot, since, ct);
        var opened = await StatisticsSql.OpenedAsync(connection, snapshot, since, ct);
        var answers = await StatisticsSql.AnswersAsync(connection, snapshot, since, ct);
        var decisions = await StatisticsSql.DecisionsAsync(connection, snapshot, since, ct);
        var decided = await StatisticsSql.DecidedAsync(connection, snapshot, ct);
        var stages = await StatisticsSql.StagesAsync(connection, snapshot, since, ct);

        return new StatisticsFacts(
            Runs: [.. runs.Select(StatisticsSql.ToRun)],
            Opened: [.. opened.Select(StatisticsSql.ToOpened)],
            Answers: [.. answers.Select(StatisticsSql.ToAnswer).OfType<OwnerWait>()],
            Decisions: [.. decisions.Select(StatisticsSql.ToDecisionWait)],
            Decided: [.. decided.Select(StatisticsSql.ToDecided)],
            Stages: [.. stages.Select(StatisticsSql.ToStage).OfType<StageFact>()]);
    }
}
