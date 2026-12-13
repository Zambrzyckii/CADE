using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Workspaces;
using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres;

internal sealed class PostgresOutboxStore(NpgsqlDataSource db) : IOutboxStore
{
    public async Task<IOutboxClaim?> ClaimNextAsync(CancellationToken ct)
    {
        while (true)
        {
            var connection = await db.OpenConnectionAsync(ct);
            var transaction = await connection.BeginTransactionAsync(ct);
            var handedOver = false;
            try
            {
                var row = await connection.QuerySingleOrDefaultAsync<ActionRow>(new CommandDefinition(
                    """
                    select id, task_id, attempt, seq, type, idempotency_key, payload::text as payload, attempts, max_attempts
                    from outbox_actions a
                    where a.status = 'pending' and a.available_at <= now()
                      and not exists (select 1 from outbox_actions b
                                      where b.task_id = a.task_id and b.seq < a.seq and b.status = 'pending')
                    order by a.id
                    limit 1
                    for update skip locked
                    """,
                    transaction: transaction,
                    cancellationToken: ct));
                if (row is null)
                {
                    return null;
                }

                var type = OutboxActionTypeNames.Parse(row.Type);
                object payload;
                try
                {
                    payload = OutboxPayloadCodec.Deserialize(type, row.Payload);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    await PostgresOutboxClaim.WriteFailureAsync(
                        connection, transaction, row.Id, row.TaskId, row.Attempt, type,
                        $"could not read the payload: {error.Message}", null, ct);
                    await transaction.CommitAsync(ct);
                    continue;
                }

                var action = new OutboxAction(
                    row.Id, row.TaskId, row.Attempt, row.Seq, type, row.IdempotencyKey, payload, row.Attempts, row.MaxAttempts);
                handedOver = true;
                return new PostgresOutboxClaim(connection, transaction, action);
            }
            finally
            {
                if (!handedOver)
                {
                    await transaction.DisposeAsync();
                    await connection.DisposeAsync();
                }
            }
        }
    }

    public async Task<IReadOnlyList<WorkspaceLocation>> WorkspacesInUseAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        var locations = await connection.QueryAsync<string>(new CommandDefinition(
            """
            select distinct a.payload ->> 'workspace'
            from outbox_actions a join tasks t on t.id = a.task_id
            where a.type = 'push_branch' and t.status in ('delivering', 'needs_human')
              and a.payload ->> 'workspace' is not null
            """,
            cancellationToken: ct));
        return [.. locations.Select(WorkspaceLocation.Parse)];
    }

    private sealed class ActionRow
    {
        public long Id { get; set; }

        public long TaskId { get; set; }

        public int Attempt { get; set; }

        public int Seq { get; set; }

        public string Type { get; set; } = "";

        public string IdempotencyKey { get; set; } = "";

        public string Payload { get; set; } = "";

        public int Attempts { get; set; }

        public int MaxAttempts { get; set; }
    }
}
