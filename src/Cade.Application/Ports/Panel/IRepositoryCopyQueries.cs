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
}
