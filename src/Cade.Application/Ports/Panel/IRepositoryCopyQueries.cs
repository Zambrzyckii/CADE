using Cade.Application.Outbox;
using Cade.Application.Panel.Items;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Application.Ports.Panel;

public interface IRepositoryCopyQueries
{
    Task<IReadOnlyList<CopiedRepository>> ListRepositoriesAsync(CancellationToken ct);

    // By number, the highest first. Closed holds the merged ones too.
    Task<IReadOnlyList<CopiedItem>> ListItemsAsync(
        RepositoryId repository, RepositoryItemKind kind, bool open, int take, CancellationToken ct);

    Task<IReadOnlyList<CopiedItem>> ListItemsAmongAsync(IReadOnlyCollection<RepositoryItemId> items, CancellationToken ct);

    // Null when the copy has no such item.
    Task<CopiedItemDetail?> FindItemAsync(RepositoryItemId item, CancellationToken ct);

    // The newest action of each item. A key is the id that the caller gave.
    Task<IReadOnlyDictionary<RepositoryItemId, SentItemAction>> LastSentAsync(
        IReadOnlyCollection<RepositoryItemId> items, CancellationToken ct);

    // The action of the item with this type and purpose, whatever came after it. Null when none is stored.
    Task<SentItemAction?> FindSentAsync(
        RepositoryItemId item, OutboxActionType type, OutboxPurpose purpose, CancellationToken ct);
}
