using Cade.Adapters.Postgres.Connection;
using Cade.Domain.Errors;
using Npgsql;

namespace Cade.Tests.Adapters.Postgres.Connection;

public sealed class PostgresConnectionsTests
{
    [Fact]
    public async Task Connection_that_could_not_be_made_is_transient()
    {
        var failure = new NpgsqlException("Failed to connect to 127.0.0.1:55432", new TimeoutException());

        var error = await Assert.ThrowsAsync<TransientException>(() => FailWith(failure));

        Assert.Equal("No connection to the database could be opened: Failed to connect to 127.0.0.1:55432", error.Message);
        Assert.Same(failure, error.InnerException);
    }

    [Fact]
    public async Task Server_that_takes_no_more_connections_is_transient()
    {
        var failure = new PostgresException(
            "sorry, too many clients already", "FATAL", "FATAL", PostgresErrorCodes.TooManyConnections);

        await Assert.ThrowsAsync<TransientException>(() => FailWith(failure));
    }

    [Fact]
    public async Task Failure_that_is_not_transient_passes_unchanged()
    {
        var failure = new PostgresException(
            "password authentication failed", "FATAL", "FATAL", PostgresErrorCodes.InvalidPassword);

        var error = await Assert.ThrowsAsync<PostgresException>(() => FailWith(failure));

        Assert.Same(failure, error);
    }

    private static Task<NpgsqlConnection> FailWith(Exception failure) =>
        PostgresConnections.Guard(() => ValueTask.FromException<NpgsqlConnection>(failure));
}
