using Cade.Adapters.Postgres.Connection;
using Cade.Application.Ports.Repositories;
using Cade.Domain.Repositories;
using Npgsql;

namespace Cade.Adapters.Postgres.Workspaces;

internal sealed class PostgresRepositoryLock(NpgsqlDataSource db) : IRepositoryLock
{
    public async Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct)
    {
        var connection = await db.OpenAsync(ct);
        try
        {
            var key = repository.ToString();
            await connection.ExecuteAsync(
                """select pg_advisory_lock(hashtextextended('mirror:' || @repo, 0))""",
                new { repo = key },
                transaction: null,
                ct);
            return new RepositoryLockHandle(connection, key);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
