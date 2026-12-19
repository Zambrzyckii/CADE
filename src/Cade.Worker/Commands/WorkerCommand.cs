using Cade.Worker.CommandLine;
using Cade.Worker.Hosting;
using Microsoft.Extensions.Hosting;

namespace Cade.Worker.Commands;

internal sealed class WorkerCommand(IHostApplicationLifetime lifetime, WorkerFailure failure)
{
    public async Task<ExitCode> RunAsync()
    {
        // QueueWorkerService records a failed startup sweep and returns, which does not stop the host. The failure token ends
        // the wait as well, so the command reports that failure instead of waiting for a shutdown signal.
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping, failure.Token);
        await Task.Delay(Timeout.Infinite, ended.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        failure.ThrowIfRecorded();
        return ExitCode.Success;
    }
}
