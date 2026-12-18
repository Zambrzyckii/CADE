using Cade.Domain.Errors;
using Npgsql;

namespace Cade.Adapters.Postgres;

// Every connection of the adapter is opened here. An NpgsqlException whose IsTransient is true, such as a refused or
// timed-out connection or a server that accepts no more connections, becomes a TransientException. Every other
// failure passes unchanged.
internal static class PostgresConnections
{
    public static Task<NpgsqlConnection> OpenAsync(this NpgsqlDataSource db, CancellationToken ct) =>
        Guard(() => db.OpenConnectionAsync(ct));

    internal static async Task<NpgsqlConnection> Guard(Func<ValueTask<NpgsqlConnection>> open)
    {
        try
        {
            return await open();
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            throw new TransientException($"No connection to the database could be opened: {exception.Message}", exception);
        }
    }
}
