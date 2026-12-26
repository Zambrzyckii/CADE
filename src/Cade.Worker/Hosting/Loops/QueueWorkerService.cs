using Cade.Application.Queue;
using Cade.Application.Queue.Recovery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting.Loops;

internal sealed class QueueWorkerService(
    StartupSweep sweep, QueueWorker worker, IOptions<QueueOptions> options, WorkerFailure failure, StartupSignal startup)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await sweep.RunAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            failure.Record(exception);
            return;
        }

        startup.CompleteSweep();
        await Task.WhenAll(
            Enumerable.Range(1, options.Value.Concurrency).Select(slot => worker.RunSlotAsync(slot, stoppingToken)));
    }
}
