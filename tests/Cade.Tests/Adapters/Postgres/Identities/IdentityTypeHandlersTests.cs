using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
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
    public async Task TaskKey_round_trips_through_dapper() =>
        Assert.Equal(new TaskKey(5_000_000_000), await RoundTripAsync(new TaskKey(5_000_000_000)));

    [Fact]
    public async Task IssueKey_round_trips_through_dapper() =>
        Assert.Equal(new IssueKey(5_000_000_001), await RoundTripAsync(new IssueKey(5_000_000_001)));

    [Fact]
    public async Task IssueNumber_round_trips_through_dapper() =>
        Assert.Equal(new IssueNumber(42), await RoundTripAsync(new IssueNumber(42)));

    [Fact]
    public async Task PullRequestNumber_round_trips_through_dapper() =>
        Assert.Equal(new PullRequestNumber(43), await RoundTripAsync(new PullRequestNumber(43)));

    [Fact]
    public async Task CommentId_round_trips_through_dapper() =>
        Assert.Equal(new CommentId(5_000_000_002), await RoundTripAsync(new CommentId(5_000_000_002)));
}
