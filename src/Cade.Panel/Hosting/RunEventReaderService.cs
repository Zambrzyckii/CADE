using System.Text.RegularExpressions;
using Cade.Application.Panel;
using Cade.Application.Ports;
using Cade.Application.Secrets;
using Cade.Domain.Secrets;

namespace Cade.Panel.Hosting;

internal sealed class RunEventReaderService(
    IRunEventSource source,
    RunEventLog log,
    [FromKeyedServices(SecretStores.Postgres)] ISecretStore secretStore,
    TimeProvider time,
    ILogger<RunEventReaderService> logger) : BackgroundService
{
    private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(5);

    // Every end of the reading but the stop is waited out, so that a source that keeps failing does not make it spin.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var secrets = secretStore.Read();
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
                Log.RunEventReadingFailed(logger, Redacted(secrets, exception));
            }

            await Task.Delay(RetryWait, time, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    // A pattern of the redaction can time out, and an exception from here would stop the panel.
    private static string Redacted(SecretSet secrets, Exception exception)
    {
        try
        {
            return secrets.Redact(exception.Message);
        }
        catch (RegexMatchTimeoutException)
        {
            return exception.GetType().Name;
        }
    }
}
