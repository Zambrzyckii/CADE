using Cade.Domain.Repositories;
using Dapper;

namespace Cade.Tests.Adapters.Postgres.Identities;

[Trait("Category", "Postgres")]
public sealed class IdentityTypeHandlersTests : IAsyncLifetime
{
    private PostgresTestDatabase _database = null!;

    public async ValueTask InitializeAsync() => _database = await PostgresTestDatabase.CreateAsync(migrate: false);

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private async Task<T> RoundTripAsync<T>(T value)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken);
        return await connection.QuerySingleAsync<T>("select @value", new { value });
    }

    [Fact]
    public async Task CommentId_round_trips_through_dapper() =>
        Assert.Equal(new CommentId(5_000_000_002), await RoundTripAsync(new CommentId(5_000_000_002)));
}
