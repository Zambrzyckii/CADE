using Cade.Application.Delivery;
using Cade.Application.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class MergeObserverService(
    MergeObserver observer, IOptions<QueueOptions> options, ILogger<MergeObserverService> logger)
    : PollingService("merge observer", TimeSpan.FromSeconds(options.Value.MergePollSeconds), logger)
{
    protected override Task TickAsync(CancellationToken ct) => observer.ObserveOnceAsync(ct);
}
