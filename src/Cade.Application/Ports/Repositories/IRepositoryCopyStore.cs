using Cade.Application.RepositoryCopy;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Application.Ports.Repositories;

public interface IRepositoryCopyStore
{
    // Null when the repository has no copy yet.
    Task<CopyState?> FindStateAsync(RepositoryId repository, CancellationToken ct);

    Task RecordReadingAsync(RepositoryReading reading, CancellationToken ct);

    // Also replaces the labels and removes every item that the reading did not see.
    Task RecordFullReadingAsync(RepositoryReading reading, IReadOnlyList<string> labels, CancellationToken ct);

    // Does nothing when the repository has no copy.
    Task RecordItemAsync(RepositoryId repository, RepositoryItemSnapshot item, DateTimeOffset readAt, CancellationToken ct);

    Task RemoveItemAsync(RepositoryItemId item, CancellationToken ct);

    Task<IReadOnlyList<ChecksDue>> ListChecksDueAsync(RepositoryId repository, DateTimeOffset now, CancellationToken ct);

    // A null status says that the checks could not be read.
    Task RecordChecksAsync(
        RepositoryItemId item, CommitId head, CommitChecksStatus? status, DateTimeOffset readAt, CancellationToken ct);

    Task RecordFailureAsync(WatchedRepository watched, string failure, DateTimeOffset at, CancellationToken ct);

    Task RemoveUnwatchedAsync(IReadOnlyList<RepositoryId> watched, CancellationToken ct);
}
