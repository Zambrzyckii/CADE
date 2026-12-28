using Cade.Application.Ports.Repositories;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Tests.Worker.Hosting.Loops;

internal sealed class NoCopyStore : IRepositoryCopyStore
{
    public Task<CopyState?> FindStateAsync(RepositoryId repository, CancellationToken ct) => throw new NotSupportedException();

    public Task RecordReadingAsync(RepositoryReading reading, CancellationToken ct) => throw new NotSupportedException();

    public Task RecordFullReadingAsync(RepositoryReading reading, IReadOnlyList<string> labels, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RecordItemAsync(
        RepositoryId repository, RepositoryItemSnapshot item, DateTimeOffset readAt, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RemoveItemAsync(RepositoryItemId item, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<ChecksDue>> ListChecksDueAsync(RepositoryId repository, DateTimeOffset now, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RecordChecksAsync(
        RepositoryItemId item, CommitId head, CommitChecksStatus? status, DateTimeOffset readAt, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RecordFailureAsync(WatchedRepository watched, string failure, DateTimeOffset at, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task RemoveUnwatchedAsync(IReadOnlyList<RepositoryId> watched, CancellationToken ct) =>
        throw new NotSupportedException();
}
