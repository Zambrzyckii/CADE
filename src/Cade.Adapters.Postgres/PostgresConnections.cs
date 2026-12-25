using Cade.Domain.Errors;
using Npgsql;

namespace Cade.Adapters.Postgres;

/// <summary>
/// Opens every connection of the adapter.
/// A failure whose <see cref="NpgsqlException.IsTransient"/> is true becomes a <see cref="TransientException"/>.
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
