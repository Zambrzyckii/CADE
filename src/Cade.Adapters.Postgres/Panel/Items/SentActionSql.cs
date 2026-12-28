using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Outbox;
using Cade.Adapters.Postgres.Outbox.Payloads;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Panel.Items;
using Cade.Domain.Errors;
using Cade.Domain.Repositories.Items;
using Npgsql;
using static Cade.Adapters.Postgres.Panel.StoredValues;

namespace Cade.Adapters.Postgres.Panel.Items;

internal static class SentActionSql
{
    private const string ActionColumns =
        """
            item_repo, item_number, idempotency_key, type, status,
            case when status = @done then (result ->> 'commentId')::bigint end as comment_id, last_error, updated_at
        from outbox_actions
        """;

    internal static Task<IEnumerable<SentItemActionRow>> LastSentAsync(
        NpgsqlConnection connection, IReadOnlyCollection<RepositoryItemId> items, CancellationToken ct) =>
        connection.QueryAsync<SentItemActionRow>(
            "select distinct on (item_repo, item_number) " + ActionColumns
                + " where (item_repo, item_number) in (select * from unnest(@repos, @numbers))"
                + " order by item_repo, item_number, seq desc",
            new
            {
                repos = items.Select(item => TaskSql.LowercaseRepository(item.Repository)).ToArray(),
                numbers = items.Select(item => item.Number.Value).ToArray(),
                done = OutboxStatusNames.Done,
            },
            transaction: null,
            ct);

    internal static Task<SentItemActionRow?> FindAsync(NpgsqlConnection connection, string key, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<SentItemActionRow>(
            "select " + ActionColumns + " where idempotency_key = @key",
            new { key, done = OutboxStatusNames.Done },
            transaction: null,
            ct);

    internal static SentItemAction ToSentAction(SentItemActionRow row)
    {
        var key = row.IdempotencyKey;
        var type = Word<OutboxActionType>(
            OutboxActionTypeNames.TryParse, table: OutboxPayloadCodec.Table, key: key, column: "type", value: row.Type);
        var changedAt = TaskSql.ToUtc(row.UpdatedAt);

        return row.Status switch
        {
            OutboxStatusNames.Pending => new SentItemAction.Waiting(type, changedAt),
            OutboxStatusNames.Done => ToDone(row, type, changedAt),
            OutboxStatusNames.Failed => new SentItemAction.Failed(type, changedAt, row.LastError),
            OutboxStatusNames.Skipped => new SentItemAction.Failed(type, changedAt, row.LastError),
            _ => throw TaskSql.Unknown(table: OutboxPayloadCodec.Table, key: key, column: "status", value: row.Status),
        };
    }

    private static SentItemAction.Done ToDone(SentItemActionRow row, OutboxActionType type, DateTimeOffset changedAt)
    {
        if (type == OutboxActionType.PostOwnerComment && row.CommentId is null)
        {
            throw new StoredDataException(
                table: OutboxPayloadCodec.Table, key: row.IdempotencyKey, reason: "its result has no commentId");
        }

        return new SentItemAction.Done(type, changedAt, row.CommentId);
    }
}
