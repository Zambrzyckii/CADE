using Cade.Application.Ports;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue;

public sealed class StartupSweep(
    ISandboxRuntime runtime, IWorkspaceStore workspaces, IOutboxStore outbox, ILogger<StartupSweep> logger)
{
    // Runs before any slot claims a task, so every sandbox, run network and workspace folder on this host belongs to a worker
    // that is gone. It assumes one worker process per host. A git directory that a delivering task still needs is kept.
    public async Task<StartupReport> RunAsync(CancellationToken ct)
    {
        var sandboxes = await runtime.RemoveAllAsync(ct);
        var networks = await runtime.RemoveAllNetworksAsync(ct);
        var report = workspaces.Sweep(await outbox.WorkspacesInUseAsync(ct));
        foreach (var failure in report.Failures)
        {
            Log.StartupSweepFailed(logger, failure);
        }

        Log.StartupSweepFinished(logger, sandboxes, networks, report.WorkspacesArchived, report.GitDirectoriesRemoved);
        return new StartupReport(sandboxes, report.WorkspacesArchived, report.GitDirectoriesRemoved, networks);
    }
}
