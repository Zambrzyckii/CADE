using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cade.Worker.Hosting.Loops;

internal abstract class PollingService(string name, TimeSpan wait, ILogger logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var failed = false;
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Log.LoopFailed(logger, name, exception);
                failed = true;
            }

            await Task.Delay(WaitAfter(failed), stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    protected abstract Task TickAsync(CancellationToken ct);

    protected virtual TimeSpan WaitAfter(bool failed) => wait;
}
