using Cade.Application.Panel;
using Cade.Application.Ports;
using Cade.Panel.Security;

namespace Cade.Panel.Hosting;

internal sealed class RunEventReaderService(
    IRunEventSource source,
    RunEventLog log,
    FailureText failureText,
    TimeProvider time,
    ILogger<RunEventReaderService> logger) : BackgroundService
{
    private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(5);

    // Every end of the reading but the stop is waited out, so that a source that keeps failing does not make it spin.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var runEvent in source.ReadAllAsync(stoppingToken))
                {
                    log.Append(runEvent);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Log.RunEventReadingFailed(logger, failureText.Of(exception));
            }

            await Task.Delay(RetryWait, time, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
