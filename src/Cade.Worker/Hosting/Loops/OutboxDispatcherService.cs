using Cade.Application.Outbox.Dispatch;
using Cade.Application.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class OutboxDispatcherService(
    OutboxDispatcher dispatcher, IOptions<QueueOptions> options, ILogger<OutboxDispatcherService> logger)
    : PollingService("outbox dispatcher", TimeSpan.FromSeconds(options.Value.PollSeconds), logger)
{
    protected override async Task TickAsync(CancellationToken ct)
    {
        while (await dispatcher.DispatchOnceAsync(ct))
        {
        }
    }
}
