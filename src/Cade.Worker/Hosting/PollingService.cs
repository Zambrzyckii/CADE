using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cade.Worker.Hosting;

internal abstract class PollingService(string name, TimeSpan wait, ILogger logger) : BackgroundService
{
    // A cancel once the host is stopping ends the loop without a log line, because a stop is not a failure. Any other
    // exception is logged and waited out, so one failed tick neither stops the worker nor makes the loop spin.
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

    // Asked after every tick that did not end the loop. failed is true when the tick threw anything but the stop's cancel.
    protected virtual TimeSpan WaitAfter(bool failed) => wait;
}
