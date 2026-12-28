using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Dispatch;
using Cade.Domain.Findings;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;
using Npgsql;

namespace Cade.Adapters.Postgres.Outbox.Claiming;

internal static class OutboxClaimSql
{
    internal static async Task<ActionRow?> LockNextRowAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct)
    {
        return await connection.QuerySingleOrDefaultAsync<ActionRow>(
            """
            select id, task_id, attempt, issue_id, finding_id, seq, type, idempotency_key, payload::text as payload,
                   attempts, max_attempts, traceparent, item_repo, item_number,
                   extract(epoch from now() - created_at)::float8 as waited_seconds
            from outbox_actions a
            where a.status = @pending and a.available_at <= now()
              and not exists (select 1 from outbox_actions b
                              where (b.task_id = a.task_id or b.issue_id = a.issue_id or b.finding_id = a.finding_id
                                      or (b.item_repo = a.item_repo and b.item_number = a.item_number))
                                and b.seq < a.seq and b.status = @pending)
            order by a.id
            limit 1
            for update skip locked
            """,
            new { pending = OutboxStatusNames.Pending },
            transaction,
            ct);
    }

    // The type is read outside the catch, because outbox_actions_type_check keeps every stored type known.
    internal static async Task<OutboxAction?> ReadPayloadOrFailAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, ActionRow row, CancellationToken ct)
    {
        var type = StoredType(row.IdempotencyKey, row.Type);
        TaskKey? task = row.TaskId is { } id ? new TaskKey(id) : null;
        object payload;
        RepositoryItemId? item;
        try
        {
            payload = OutboxPayloadCodec.Deserialize(row.IdempotencyKey, type, row.Payload);
            item = StoredItem(row);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            var failure = new OutboxFailure(
                Id: row.Id, IdempotencyKey: row.IdempotencyKey, Task: task, Attempt: row.Attempt, Type: type,
                Error: $"could not read the payload: {error.Message}");
            await OutboxFailureSql.FailForGoodAsync(connection, transaction, failure, ct);
            return null;
        }

        return new OutboxAction(
            Id: row.Id,
            TaskKey: task,
            Attempt: row.Attempt,
            Seq: row.Seq,
            Type: type,
            IdempotencyKey: row.IdempotencyKey,
            Payload: payload,
            Tries: row.Attempts,
            MaxTries: row.MaxAttempts,
            IssueKey: row.IssueId is { } issue ? new IssueKey(issue) : null,
            FindingKey: row.FindingId is { } finding ? new FindingKey(finding) : null,
            TraceParent: row.TraceParent,
            Item: item,
            Waited: item is null ? TimeSpan.Zero : TimeSpan.FromSeconds(row.WaitedSeconds));
    }

    private static RepositoryItemId? StoredItem(ActionRow row) =>
        row is { ItemRepo: { } repo, ItemNumber: { } number }
            ? new RepositoryItemId(RepositoryId.Parse(repo), new IssueNumber(number))
            : null;

    private static OutboxActionType StoredType(string key, string type) =>
        OutboxActionTypeNames.TryParse(type, out var parsed)
            ? parsed
            : throw TaskSql.Unknown(table: "outbox_actions", key: key, column: "type", value: type);
}
