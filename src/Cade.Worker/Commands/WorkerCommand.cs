using Cade.Worker.CommandLine;
using Cade.Worker.Hosting;
using Microsoft.Extensions.Hosting;

namespace Cade.Worker.Commands;

internal sealed class WorkerCommand(IHostApplicationLifetime lifetime, WorkerFailure failure)
{
    /// <summary>
    /// The wait ends on the failure token as well as on the stop of the host.
    /// <see cref="QueueWorkerService"/> records a failed startup sweep and returns, which does not stop the host.
    /// The command then reports that failure instead of waiting for a shutdown signal.
    /// </summary>
    public async Task<ExitCode> RunAsync()
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping, failure.Token);
        await Task.Delay(Timeout.Infinite, ended.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        failure.ThrowIfRecorded();
        return ExitCode.Success;
    }
}
