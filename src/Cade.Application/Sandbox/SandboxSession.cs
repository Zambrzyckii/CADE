using Cade.Application.Ports;
using Cade.Domain.Agents;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Sandbox;

public sealed class SandboxSession(ISandboxRuntime runtime, TimeProvider clock, ILogger<SandboxSession> logger)
{
    public async Task<SandboxExit> RunAsync(
        SandboxSpec spec, Func<OutputLine, ValueTask> onLine, TimeSpan timeout, SecretSet secrets, CancellationToken ct)
    {
        using var timeoutSource = new CancellationTokenSource(timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutSource.Token);

        long? exitCode = null;
        var timedOut = false;
        var failing = false;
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
            failing = true;
            throw;
        }
        finally
        {
            try
            {
                await runtime.RemoveAsync(spec.Name, CancellationToken.None);
            }
            catch (Exception exception) when (failing)
            {
                // The exception that is already leaving must reach the caller. After a timeout the run returns
                // normally, so a removal failure is not swallowed there.
                Log.SandboxRemovalFailed(logger, spec.Name.Value, secrets.Redact(exception.Message));
            }
        }

        return new SandboxExit(exitCode, timedOut ? Termination.TimedOut : Termination.Exited);
    }
}
