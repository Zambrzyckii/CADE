using Cade.Adapters.Postgres.Connection;
using Npgsql;

namespace Cade.Adapters.Postgres.Workspaces;

internal sealed class RepositoryLockHandle(NpgsqlConnection connection, string repo) : IAsyncDisposable
{
    private bool _released;

    public async ValueTask DisposeAsync()
    {
        if (_released)
        {
            return;
        }

        _released = true;
        try
        {
            await connection.ExecuteAsync(
                """select pg_advisory_unlock(hashtextextended('mirror:' || @repo, 0))""",
                new { repo },
                transaction: null,
                CancellationToken.None);
        }
        finally
        {
            await connection.DisposeAsync();
        }
    }
}
