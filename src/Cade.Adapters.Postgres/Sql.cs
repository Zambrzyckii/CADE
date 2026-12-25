using Dapper;
using Npgsql;

namespace Cade.Adapters.Postgres;

/// <summary>
/// Dapper takes a cancellation token only inside a <see cref="CommandDefinition"/>.
/// So every statement of the adapter runs through these methods.
/// </summary>
internal static class Sql
{
    public static Task<int> ExecuteAsync(
        this NpgsqlConnection connection, string sql, object? args, NpgsqlTransaction? transaction, CancellationToken ct) =>
        SqlMapper.ExecuteAsync(connection, new CommandDefinition(sql, args, transaction, cancellationToken: ct));

    public static Task<IEnumerable<T>> QueryAsync<T>(
        this NpgsqlConnection connection, string sql, object? args, NpgsqlTransaction? transaction, CancellationToken ct) =>
        SqlMapper.QueryAsync<T>(connection, new CommandDefinition(sql, args, transaction, cancellationToken: ct));

    public static Task<T> QuerySingleAsync<T>(
        this NpgsqlConnection connection, string sql, object? args, NpgsqlTransaction? transaction, CancellationToken ct) =>
        SqlMapper.QuerySingleAsync<T>(connection, new CommandDefinition(sql, args, transaction, cancellationToken: ct));

    public static Task<T?> QuerySingleOrDefaultAsync<T>(
        this NpgsqlConnection connection, string sql, object? args, NpgsqlTransaction? transaction, CancellationToken ct) =>
        SqlMapper.QuerySingleOrDefaultAsync<T>(connection, new CommandDefinition(sql, args, transaction, cancellationToken: ct));
}
