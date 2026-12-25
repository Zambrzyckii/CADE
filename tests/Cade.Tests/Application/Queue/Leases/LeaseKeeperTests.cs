using Cade.Adapters.Postgres.Queue;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;
using Dapper;
using Microsoft.Extensions.Logging.Abstractions;

namespace Cade.Tests.Application.Queue.Leases;

[Trait("Category", "Postgres")]
public sealed class LeaseKeeperTests : IAsyncLifetime
{
    private const string TaskFile =
        "# Add a sample thing\n\n## Goal\nDo the thing.\n\n## Acceptance criteria\n- It is done.\n\n## Kind\nchore\n";

    private PostgresTestDatabase _database = null!;
    private PostgresTaskQueue _queue = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _database = await PostgresTestDatabase.CreateAsync();
        _queue = new PostgresTaskQueue(_database.DataSource);
    }

    public async ValueTask DisposeAsync()
    {
        if (_database is not null)
        {
            await _database.DisposeAsync();
        }
    }

    private async Task<Lease> ClaimAsync(TimeSpan duration)
    {
        await _queue.EnqueueAsync(
            new NewTask(
                TaskSource.File, "keeper", TaskSpec.Parse(TaskId.Parse("keeper"), TaskFile, "keeper"),
                RepositoryId.Parse("test/sample"), BranchName.Parse("main"), 0),
            Ct);
        var claim = await _queue.ClaimAsync("keeper-owner", duration, Ct)
            ?? throw new InvalidOperationException("Nothing was claimed.");
        return claim.Lease;
    }

    private async Task<T?> Scalar<T>(string sql)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<T>(sql);
    }

    private static async Task WaitUntilCancelledAsync(CancellationToken token)
    {
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = token.Register(() => cancelled.TrySetResult());
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(2), Ct);
    }

    [Fact]
    public async Task Keeper_keeps_the_lease_alive()
    {
        var lease = await ClaimAsync(TimeSpan.FromSeconds(2));
        await using var keeper = LeaseKeeper.Start(
            _queue, lease, TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(200), NullLogger.Instance, CancellationToken.None);

        await Task.Delay(TimeSpan.FromSeconds(3), Ct);

        Assert.True(await Scalar<bool>("select lease_expires_at > now() from tasks"));
        Assert.False(keeper.Token.IsCancellationRequested);
        Assert.False(keeper.Lost);
    }

    [Fact]
    public async Task Keeper_cancels_its_token_when_the_lease_is_taken()
    {
        var lease = await ClaimAsync(TimeSpan.FromSeconds(60));
        await using var keeper = LeaseKeeper.Start(
            _queue, lease, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(200), NullLogger.Instance, CancellationToken.None);
        await using (var connection = await _database.DataSource.OpenConnectionAsync(Ct))
        {
            await connection.ExecuteAsync("update tasks set attempt = attempt + 1");
        }

        await WaitUntilCancelledAsync(keeper.Token);

        Assert.True(keeper.Lost);
    }

    [Fact]
    public async Task Stopping_cancels_the_token_without_marking_the_lease_lost()
    {
        var lease = await ClaimAsync(TimeSpan.FromSeconds(60));
        using var stopping = new CancellationTokenSource();
        await using var keeper = LeaseKeeper.Start(
            _queue, lease, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(200), NullLogger.Instance, stopping.Token);

        await stopping.CancelAsync();

        await WaitUntilCancelledAsync(keeper.Token);
        Assert.False(keeper.Lost);
    }

    [Fact]
    public async Task Keeper_renews_after_stopping_until_it_is_disposed()
    {
        var lease = await ClaimAsync(TimeSpan.FromSeconds(60));
        using var stopping = new CancellationTokenSource();
        var keeper = LeaseKeeper.Start(
            _queue, lease, TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(200), NullLogger.Instance, stopping.Token);
        await stopping.CancelAsync();
        await WaitUntilCancelledAsync(keeper.Token);
        var before = await Scalar<DateTime>("select lease_expires_at from tasks");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        while (await Scalar<DateTime>("select lease_expires_at from tasks") <= before)
        {
            Assert.False(deadline.IsCancellationRequested, "The lease was not renewed after the stop.");
            await Task.Delay(50, Ct);
        }

        await keeper.DisposeAsync();
        var disposed = await Scalar<DateTime>("select lease_expires_at from tasks");
        await Task.Delay(TimeSpan.FromMilliseconds(600), Ct);

        Assert.Equal(disposed, await Scalar<DateTime>("select lease_expires_at from tasks"));
        Assert.False(keeper.Lost);
    }
}
