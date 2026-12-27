using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Panel.Commands;
using Cade.Domain.Errors;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel.Commands;

internal static class CommandQuerySql
{
    internal static Task<IEnumerable<SentCommandRow>> LastSentAsync(
        NpgsqlConnection connection, long[] tasks, CancellationToken ct) =>
        connection.QueryAsync<SentCommandRow>(
            """
            select distinct on (o.task_id) o.task_id, o.idempotency_key, o.status, o.payload::text as payload,
                (o.result->>'commentId')::bigint as comment_id, o.last_error, o.updated_at
            from outbox_actions o join tasks t on t.id = o.task_id and t.attempt = o.attempt
            where o.task_id = any(@tasks) and o.type = @postCommand and o.created_at >= t.state_since
            order by o.task_id, o.seq desc
            """,
            new { tasks, postCommand = OutboxActionTypeNames.Name(OutboxActionType.PostCommand) },
            transaction: null,
            ct);

    internal static SentCommand ToSentCommand(SentCommandRow row)
    {
        var payload = (PostCommandPayload)OutboxPayloadCodec.Deserialize(
            row.IdempotencyKey, OutboxActionType.PostCommand, row.Payload);
        var changedAt = TaskSql.ToUtc(row.UpdatedAt);

        return row.Status switch
        {
            OutboxStatusNames.Pending => new SentCommand.Waiting(payload.Kind, payload.Number, changedAt),
            OutboxStatusNames.Done => ToPosted(row, payload, changedAt),
            OutboxStatusNames.Failed => ToNotSent(row, payload, changedAt),
            OutboxStatusNames.Skipped => ToNotSent(row, payload, changedAt),
            _ => throw TaskSql.Unknown(
                table: OutboxPayloadCodec.Table, key: row.IdempotencyKey, column: "status", value: row.Status),
        };
    }

    private static SentCommand.Posted ToPosted(SentCommandRow row, PostCommandPayload payload, DateTimeOffset changedAt)
    {
        var comment = row.CommentId ?? throw new StoredDataException(
            table: OutboxPayloadCodec.Table, key: row.IdempotencyKey, reason: "its result has no commentId");
        return new SentCommand.Posted(payload.Kind, payload.Number, changedAt, comment);
    }

    private static SentCommand.NotSent ToNotSent(SentCommandRow row, PostCommandPayload payload, DateTimeOffset changedAt) =>
        new SentCommand.NotSent(payload.Kind, payload.Number, changedAt, row.LastError);
}
