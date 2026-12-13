using Cade.Application.Queue;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting;

internal sealed class QueueWorkerService(StartupSweep sweep, QueueWorker worker, IOptions<QueueOptions> options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await sweep.RunAsync(stoppingToken);
        await Task.WhenAll(
            Enumerable.Range(1, options.Value.Concurrency).Select(slot => worker.RunSlotAsync(slot, stoppingToken)));
    }
}
