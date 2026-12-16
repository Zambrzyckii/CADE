using Cade.Application.Delivery;
using Cade.Application.Queue;
using Cade.Worker.CommandLine;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Worker.Hosting;

internal sealed class MergeObserverService(
    MergeObserver observer, IOptions<QueueOptions> options, ILogger<MergeObserverService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var wait = TimeSpan.FromSeconds(options.Value.MergePollSeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await observer.ObserveOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Log.LoopFailed(logger, "merge observer", exception);
            }

            await Task.Delay(wait, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
