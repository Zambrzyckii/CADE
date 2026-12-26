using Cade.Adapters.Postgres.Workspaces;
using Cade.Domain.Repositories;

namespace Cade.Tests.Adapters.Postgres.Workspaces;

[Trait("Category", "Postgres")]
public sealed class PostgresRepositoryLockTests : IAsyncLifetime
{
    private static readonly RepositoryId Sample = RepositoryId.Parse("test/sample");
    private static readonly RepositoryId Other = RepositoryId.Parse("test/other");

    private PostgresTestDatabase _database = null!;
    private PostgresRepositoryLock _lock = null!;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync(migrate: false);
        _lock = new PostgresRepositoryLock(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    [Fact]
    public async Task Second_holder_waits_until_the_first_releases()
    {
        var first = await _lock.AcquireAsync(Sample, TestContext.Current.CancellationToken);
        using var waiting = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _lock.AcquireAsync(Sample, waiting.Token));

        await first.DisposeAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await using var second = await _lock.AcquireAsync(Sample, deadline.Token);
    }

    [Fact]
    public async Task Different_repositories_do_not_block()
    {
        await using var first = await _lock.AcquireAsync(Sample, TestContext.Current.CancellationToken);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        await using var second = await _lock.AcquireAsync(Other, deadline.Token);
    }
}
