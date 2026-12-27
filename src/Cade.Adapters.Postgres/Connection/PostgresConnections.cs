using System.Data;
using Cade.Domain.Errors;
using Npgsql;

namespace Cade.Adapters.Postgres.Connection;

internal static class PostgresConnections
{
    public static Task<NpgsqlConnection> OpenAsync(this NpgsqlDataSource db, CancellationToken ct) =>
        Guard(() => db.OpenConnectionAsync(ct));

    public static ValueTask<NpgsqlTransaction> BeginSnapshotAsync(this NpgsqlConnection connection, CancellationToken ct) =>
        connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);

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
