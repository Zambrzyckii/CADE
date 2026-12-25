using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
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
