using Cade.Application.Outbox;
using Cade.Application.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting;

internal sealed class OutboxDispatcherService(
    OutboxDispatcher dispatcher, IOptions<QueueOptions> options, ILogger<OutboxDispatcherService> logger)
    : PollingService("outbox dispatcher", TimeSpan.FromSeconds(options.Value.PollSeconds), logger)
{
    // Drains every due action before the wait, so a burst of actions does not wait PollSeconds between two of them.
    protected override async Task TickAsync(CancellationToken ct)
    {
        while (await dispatcher.DispatchOnceAsync(ct))
        {
        }
    }
}
