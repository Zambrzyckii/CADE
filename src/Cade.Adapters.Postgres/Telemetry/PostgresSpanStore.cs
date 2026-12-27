using Cade.Adapters.Postgres.Connection;
using Cade.Application.Ports;
using Cade.Application.Telemetry;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cade.Adapters.Postgres.Telemetry;

internal sealed class PostgresSpanStore(NpgsqlDataSource db, IOptions<SpanStoreOptions> options, TimeProvider clock)
    : ISpanStore
{
    private volatile int _sweptDay;

    public async Task StoreAsync(IReadOnlyList<SpanRecord> spans, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var days = options.Value.RetentionDays;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).DayNumber;
        var sweeps = days > 0 && today != _sweptDay;
        if (sweeps)
        {
            await connection.ExecuteAsync(
                """delete from spans where started_at < now() - make_interval(days => @days)""", new { days }, transaction, ct);
        }

        await connection.ExecuteAsync(
            """
            insert into spans (trace_id, span_id, parent_span_id, name, started_at, duration_ms, failed, attributes, events)
            select trace_id, span_id, parent_span_id, name, started_at, duration_ms, failed, attributes::jsonb, events::jsonb
            from unnest(@traceIds, @spanIds, @parentIds, @names, @startedAt, @durations, @failed, @attributes, @events)
                as batch(trace_id, span_id, parent_span_id, name, started_at, duration_ms, failed, attributes, events)
            on conflict (trace_id, span_id) do nothing
            """,
            SpanArrays.Of(spans),
            transaction,
            ct);
        await transaction.CommitAsync(ct);

        if (sweeps)
        {
            _sweptDay = today;
        }
    }
}
