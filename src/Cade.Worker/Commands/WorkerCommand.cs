using Cade.Worker.CommandLine;
using Cade.Worker.Hosting.Loops;
using Microsoft.Extensions.Hosting;

namespace Cade.Worker.Commands;

internal sealed class WorkerCommand(IHostApplicationLifetime lifetime, WorkerFailure failure)
{
    public async Task<ExitCode> RunAsync()
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping, failure.Token);
        await Task.Delay(Timeout.Infinite, ended.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        failure.ThrowIfRecorded();
        return ExitCode.Success;
    }
}
