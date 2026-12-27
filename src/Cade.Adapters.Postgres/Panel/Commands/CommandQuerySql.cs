using System.Globalization;
using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Intake.Commands;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Panel.Commands;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Commands;

internal static class CommandQuerySql
{
    private const string OwnerCommandsTable = "owner_commands";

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

    internal static Task<string?> PayloadAsync(NpgsqlConnection connection, string key, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<string>(
            """select payload::text from outbox_actions where idempotency_key = @key""",
            new { key },
            transaction: null,
            ct);

    internal static Task<IEnumerable<NoteRow>> NotesAsync(NpgsqlConnection connection, TaskKey task, CancellationToken ct) =>
        connection.QueryAsync<NoteRow>(
            """
            select o.id, o.idempotency_key, o.payload::text as payload, null::text as command, null::text as argument,
                o.updated_at as shown_at, o.updated_at as ordered_at
            from outbox_actions o
            where o.type = @postComment and o.status = @done
                and (o.task_id = @taskId or o.issue_id = (select i.id from issues i where i.task_id = @taskId))
            union all
            select c.comment_id, null, null, c.command, c.argument, c.commented_at, c.applied_at
            from owner_commands c
            where c.task_id = @taskId
            order by ordered_at, id
            """,
            new
            {
                taskId = task,
                postComment = OutboxActionTypeNames.Name(OutboxActionType.PostComment),
                done = OutboxStatusNames.Done,
            },
            transaction: null,
            ct);

    internal static SentCommand ToSentCommand(SentCommandRow row)
    {
        var payload = ToPayload(row.IdempotencyKey, row.Payload);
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

    internal static string ToCommandText(string key, string payload) => ToPayload(key, payload).Text;

    internal static TaskNote ToNote(NoteRow row) => row.Command is { } command ? ToOwnerNote(row, command) : ToCadeNote(row);

    private static PostCommandPayload ToPayload(string key, string json) =>
        (PostCommandPayload)OutboxPayloadCodec.Deserialize(key, OutboxActionType.PostCommand, json);

    private static SentCommand.Posted ToPosted(SentCommandRow row, PostCommandPayload payload, DateTimeOffset changedAt)
    {
        var comment = row.CommentId ?? throw new StoredDataException(
            table: OutboxPayloadCodec.Table, key: row.IdempotencyKey, reason: "its result has no commentId");
        return new SentCommand.Posted(payload.Kind, payload.Number, changedAt, comment);
    }

    private static SentCommand.NotSent ToNotSent(SentCommandRow row, PostCommandPayload payload, DateTimeOffset changedAt) =>
        new SentCommand.NotSent(payload.Kind, payload.Number, changedAt, row.LastError);

    private static TaskNote.FromOwner ToOwnerNote(NoteRow row, string command)
    {
        var kind = Word<OwnerCommandKind>(
            OwnerCommandKindNames.TryParse, table: OwnerCommandsTable, key: row.Id.ToString(CultureInfo.InvariantCulture),
            column: "command", value: command);
        return new TaskNote.FromOwner(TaskSql.ToUtc(row.ShownAt), kind, row.Argument!);
    }

    private static TaskNote.FromCade ToCadeNote(NoteRow row)
    {
        var key = row.IdempotencyKey!;
        var payload = (PostCommentPayload)OutboxPayloadCodec.Deserialize(key, OutboxActionType.PostComment, row.Payload!);
        return new TaskNote.FromCade(TaskSql.ToUtc(row.ShownAt), payload.Body);
    }
}
