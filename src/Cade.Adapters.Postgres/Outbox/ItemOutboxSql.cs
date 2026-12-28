using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Telemetry;
using Cade.Domain.Repositories.Items;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox;

internal static class ItemOutboxSql
{
    public static Task<bool?> FindSamePayloadAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string key, string payload, CancellationToken ct)
    {
        return connection.QuerySingleOrDefaultAsync<bool?>(
            """select payload = @payload::jsonb from outbox_actions where idempotency_key = @key""",
            new { key, payload },
            transaction,
            ct);
    }

    public static async Task<bool> LockOpenItemAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryItemId item, CancellationToken ct)
    {
        var number = await connection.QuerySingleOrDefaultAsync<int?>(
            """select number from repository_items where repo = @repo and number = @number and state = @open for update""",
            new
            {
                repo = TaskSql.LowercaseRepository(item.Repository),
                number = item.Number,
                open = RepositoryItemStateNames.Name(RepositoryItemState.Open),
            },
            transaction,
            ct);
        return number is not null;
    }

    public static Task<bool> HasOtherPendingAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryItemId item, string key, CancellationToken ct)
    {
        return connection.QuerySingleAsync<bool>(
            """
            select exists (select 1 from outbox_actions
                           where item_repo = @repo and item_number = @number and status = @pending and idempotency_key <> @key)
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(item.Repository),
                number = item.Number,
                pending = OutboxStatusNames.Pending,
                key,
            },
            transaction,
            ct);
    }

    public static Task<int> InsertAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryItemId item, OutboxActionType type, string key,
        string payload, CancellationToken ct)
    {
        return connection.ExecuteAsync(
            """
            insert into outbox_actions (item_repo, item_number, seq, type, idempotency_key, payload, traceparent)
            select @repo, @number, coalesce(max(seq), 0) + 1, @type, @key, @payload::jsonb, @traceParent
            from outbox_actions where item_repo = @repo and item_number = @number
            on conflict (idempotency_key) do nothing
            """,
            new
            {
                repo = TaskSql.LowercaseRepository(item.Repository),
                number = item.Number,
                type = OutboxActionTypeNames.Name(type),
                key,
                payload,
                traceParent = Spans.CurrentTraceParent,
            },
            transaction,
            ct);
    }
}
