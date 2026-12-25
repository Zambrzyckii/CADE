using Cade.Domain.Errors;
using Npgsql;

namespace Cade.Adapters.Postgres;

/// <summary>
/// Opens every connection of the adapter.
/// An <see cref="NpgsqlException"/> whose IsTransient is true becomes a <see cref="TransientException"/>.
/// Examples are a refused or timed-out connection and a server that accepts no more connections.
/// Every other failure passes unchanged.
/// </summary>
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
