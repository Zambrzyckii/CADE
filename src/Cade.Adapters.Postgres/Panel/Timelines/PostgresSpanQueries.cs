using System.Globalization;
using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Telemetry;
using Cade.Application.Panel.Timelines;
using Cade.Application.Ports.Panel;
using Cade.Application.Telemetry;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel.Timelines;

internal sealed class PostgresSpanQueries(NpgsqlDataSource db) : ISpanQueries
{
    public async Task<IReadOnlyList<SpanRecord>> ListTracesAsync(SpanSearch search, CancellationToken ct)
    {
        var runs = search.Runs.Select(run => run.Value).ToArray();
        var nights = search.Nights.Select(night => night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();

        await using var connection = await db.OpenAsync(ct);
        var rows = await connection.QueryAsync<SpanSelectRow>(
            """
            select s.trace_id, s.span_id, s.parent_span_id, s.name, s.started_at, s.duration_ms, s.failed,
                s.attributes::text as attributes, s.events::text as events
            from spans s
            where s.trace_id in (
                select trace_id from spans where attributes->>'cade.run.id' = any(@runs)
                union
                select trace_id from spans where attributes->>'cade.task.id' = @task
                union
                select trace_id from spans where attributes->>'cade.night' = any(@nights))
            order by s.started_at, s.span_id
            """,
            new { runs, task = search.Task?.Value, nights },
            transaction: null,
            ct);

        return [.. rows.Select(SpanJson.Read)];
    }
}
