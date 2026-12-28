using Cade.Adapters.Postgres.Connection;
using Cade.Adapters.Postgres.Queue;
using Cade.Application.Outbox;
using Cade.Application.Panel.Items;
using Cade.Application.Ports.Panel;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Npgsql;

namespace Cade.Adapters.Postgres.Panel.Items;

internal sealed class PostgresRepositoryCopyQueries(NpgsqlDataSource db) : IRepositoryCopyQueries
{
    public async Task<IReadOnlyList<CopiedRepository>> ListRepositoriesAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await CopyQuerySql.RepositoriesAsync(connection, ct);
        return [.. rows.Select(CopyQuerySql.ToRepository)];
    }

    public async Task<IReadOnlyList<CopiedItem>> ListItemsAsync(
        RepositoryId repository, RepositoryItemKind kind, bool open, int take, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var rows = await CopyQuerySql.ListAsync(
            connection: connection, repository: repository, kind: kind, open: open, take: take, ct: ct);
        return [.. rows.Select(CopyQuerySql.ToItem)];
    }

    public async Task<IReadOnlyList<CopiedItem>> ListItemsAmongAsync(
        IReadOnlyCollection<RepositoryItemId> items, CancellationToken ct)
    {
        if (items.Count == 0)
        {
            return [];
        }

        await using var connection = await db.OpenAsync(ct);
        var rows = await CopyQuerySql.AmongAsync(connection, items, ct);
        return [.. rows.Select(CopyQuerySql.ToItem)];
    }

    public async Task<CopiedItemDetail?> FindItemAsync(RepositoryItemId item, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var row = await CopyQuerySql.FindAsync(connection, item, ct);
        return row is null ? null : new CopiedItemDetail(CopyQuerySql.ToItem(row), row.Body, row.RepositoryLabels);
    }

    public async Task<IReadOnlyDictionary<RepositoryItemId, SentItemAction>> LastSentAsync(
        IReadOnlyCollection<RepositoryItemId> items, CancellationToken ct)
    {
        var sent = new Dictionary<RepositoryItemId, SentItemAction>();
        if (items.Count == 0)
        {
            return sent;
        }

        await using var connection = await db.OpenAsync(ct);
        var rows = await SentActionSql.LastSentAsync(connection, items, ct);
        var stored = rows.ToDictionary(row => (row.ItemRepo, row.ItemNumber), SentActionSql.ToSentAction);

        foreach (var item in items)
        {
            if (stored.TryGetValue((TaskSql.LowercaseRepository(item.Repository), item.Number.Value), out var action))
            {
                sent[item] = action;
            }
        }

        return sent;
    }

    public async Task<SentItemAction?> FindSentAsync(
        RepositoryItemId item, OutboxActionType type, OutboxPurpose purpose, CancellationToken ct)
    {
        var key = OutboxKeys.ForItem(item, type, purpose);
        await using var connection = await db.OpenAsync(ct);
        var row = await SentActionSql.FindAsync(connection, key, ct);

        return row is null ? null : SentActionSql.ToSentAction(row);
    }
}
