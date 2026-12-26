using Cade.Application.Ports.Runs;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox.Session;

public sealed class SandboxSession(ISandboxRuntime runtime, TimeProvider clock, ILogger<SandboxSession> logger)
{
    /// <summary>
    /// The removal after the try block is not guarded.
    /// After a timeout the run returns normally and nothing else would report a removal failure.
    /// </summary>
    public async Task<SandboxExit> RunAsync(
        SandboxSpec spec, Func<OutputLine, ValueTask> onLine, TimeSpan timeout, SecretSet secrets, CancellationToken ct)
    {
        using var timeoutSource = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutSource.Token);

        long? exitCode = null;
        var timedOut = false;
        try
        {
            await runtime.StartAsync(spec, linked.Token);
            await foreach (var line in runtime.ReadOutputAsync(spec.Name, linked.Token))
            {
                await onLine(line);
            }

            exitCode = await runtime.WaitAsync(spec.Name, linked.Token);
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            timedOut = true;
        }
        catch
        {
            await RemoveQuietlyAsync(spec.Name, secrets);
            throw;
        }

        await runtime.RemoveAsync(spec.Name, CancellationToken.None);
        return new SandboxExit(exitCode, timedOut ? Termination.TimedOut : Termination.Exited);
    }

    /// <summary>The exception that is already leaving must reach the caller, so a removal failure here is only logged.</summary>
    private async Task RemoveQuietlyAsync(SandboxName name, SecretSet secrets)
    {
        try
        {
            await runtime.RemoveAsync(name, CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.SandboxRemovalFailed(logger: logger, sandbox: name.Value, error: secrets.Redact(exception.Message));
        }
    }
}
