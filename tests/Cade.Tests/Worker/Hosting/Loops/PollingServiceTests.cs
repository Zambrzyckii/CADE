using Cade.Application.Outbox.Dispatch;
using Cade.Application.Outbox.Items;
using Cade.Application.Queue;
using Cade.Application.Queue.Recovery;
using Cade.Worker.Hosting.Loops;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Worker.Hosting.Loops;

public sealed class PollingServiceTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(200);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Failure_waits_before_the_next_tick()
    {
        var logger = new CapturingLogger<PollingServiceTests>();
        using var loop = new FailingLoop(TimeSpan.FromHours(1), logger);

        await RunUntilQuietAsync(loop, loop.Waiting);

        Assert.Equal(1, loop.Ticks);
        Assert.Equal((true, TimeSpan.FromHours(1)), Assert.Single(loop.Waits));
        Assert.Equal("The test loop failed and goes on", Assert.Single(logger.Entries).Message);
        Assert.True(loop.ExecuteTask?.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Reaper_waits_less_after_a_failure()
    {
        var queue = new FailingOnceQueue();
        var logger = new CapturingLogger<ReaperService>();
        var options = Options.Create(new QueueOptions { ReaperPollSeconds = 3600, PollSeconds = 0 });
        using var service = new ReaperService(new Reaper(queue, NullLogger<Reaper>.Instance), options, logger);

        await RunUntilQuietAsync(service, queue.ReapedAgain);

        Assert.Equal(2, queue.Reaps);
        Assert.Equal("The reaper loop failed and goes on", Assert.Single(logger.Entries).Message);
    }

    [Fact]
    public async Task Dispatcher_drains_before_waiting()
    {
        var store = new DueActions(3);
        var items = new FakeItemHost(new FakeRepositoryHost("unused"));
        var runner = new ItemActionRunner(items, new NoCopyStore(), TimeProvider.System, NullLogger<ItemActionRunner>.Instance);
        var dispatcher = new OutboxDispatcher(
            store, [], new NoSecrets(), new NoWorkspaces(), runner, NullLogger<OutboxDispatcher>.Instance);
        var options = Options.Create(new QueueOptions { PollSeconds = 3600 });
        using var service = new OutboxDispatcherService(dispatcher, options, NullLogger<OutboxDispatcherService>.Instance);

        await RunUntilQuietAsync(service, store.Drained);

        Assert.Equal(4, store.Claims);
    }

    // The quiet time after the signal lets a loop that does not wait tick again before the stop.
    private static async Task RunUntilQuietAsync(BackgroundService service, Task signal)
    {
        await service.StartAsync(Ct);
        await signal.WaitAsync(Deadline, Ct);
        await Task.Delay(Quiet, Ct);
        await service.StopAsync(Ct);
    }
}
