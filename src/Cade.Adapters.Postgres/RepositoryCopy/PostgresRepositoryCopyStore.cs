using Cade.Adapters.Postgres.Connection;
using Cade.Application.Ports.Repositories;
using Cade.Application.RepositoryCopy;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Npgsql;

namespace Cade.Adapters.Postgres.RepositoryCopy;

internal sealed class PostgresRepositoryCopyStore(NpgsqlDataSource dataSource) : IRepositoryCopyStore
{
    public async Task<CopyState?> FindStateAsync(RepositoryId repository, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        return await CopyReadingSql.FindStateAsync(connection, repository, ct);
    }

    public async Task RecordReadingAsync(RepositoryReading reading, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await CopyReadingSql.RecordRepositoryAsync(connection, transaction, reading, fullReadAt: null, ct);
        await RecordItemsAsync(connection, transaction, reading, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task RecordFullReadingAsync(RepositoryReading reading, IReadOnlyList<string> labels, CancellationToken ct)
    {
        var repository = reading.Watched.Repository;
        await using var connection = await dataSource.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await CopyReadingSql.RecordRepositoryAsync(connection, transaction, reading, fullReadAt: reading.StartedAt, ct);
        await RecordItemsAsync(connection, transaction, reading, ct);

        await CopyReadingSql.RemoveUnseenAsync(connection, transaction, repository, reading.StartedAt, ct);
        await CopyReadingSql.ReplaceLabelsAsync(connection, transaction, repository, labels, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task RecordItemAsync(
        RepositoryId repository, RepositoryItemSnapshot item, DateTimeOffset readAt, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await CopyReadingSql.RecordItemAsync(
            connection: connection, transaction: transaction, repository: repository, item: item, readAt: readAt, ct: ct);

        await transaction.CommitAsync(ct);
    }

    public async Task RemoveItemAsync(RepositoryItemId item, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await CopyReadingSql.RemoveItemAsync(connection, item, ct);
    }

    public async Task<IReadOnlyList<ChecksDue>> ListChecksDueAsync(
        RepositoryId repository, DateTimeOffset now, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        return await CopyChecksSql.ListDueAsync(connection, repository, now, ct);
    }

    public async Task RecordChecksAsync(
        RepositoryItemId item, CommitId head, CommitChecksStatus? status, DateTimeOffset readAt, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await CopyChecksSql.RecordAsync(
            connection: connection, item: item, head: head, status: status, readAt: readAt, ct: ct);
    }

    public async Task RecordFailureAsync(WatchedRepository watched, string failure, DateTimeOffset at, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await CopyReadingSql.RecordFailureAsync(connection, watched, failure, at, ct);
    }

    public async Task RemoveUnwatchedAsync(IReadOnlyList<RepositoryId> watched, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenAsync(ct);
        await CopyReadingSql.RemoveUnwatchedAsync(connection, watched, ct);
    }

    private static async Task RecordItemsAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, RepositoryReading reading, CancellationToken ct)
    {
        foreach (var item in reading.Items)
        {
            await CopyReadingSql.RecordItemAsync(
                connection: connection, transaction: transaction, repository: reading.Watched.Repository, item: item,
                readAt: reading.StartedAt, ct: ct);
        }
    }
}
