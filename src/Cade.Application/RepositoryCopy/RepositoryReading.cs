using Cade.Domain.Repositories.Items;

namespace Cade.Application.RepositoryCopy;

public sealed record RepositoryReading(
    WatchedRepository Watched, DateTimeOffset StartedAt, IReadOnlyList<RepositoryItemSnapshot> Items);
