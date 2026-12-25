using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Runs;
using Cade.Application.Ports.Tasks;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Queue.Recovery;

public sealed class StartupSweep(
    ISandboxRuntime runtime, IWorkspaceStore workspaces, IOutboxStore outbox, ILogger<StartupSweep> logger)
{
    /// <summary>
    /// Call before any slot claims a task, with one worker process on the host.
    /// Every sandbox, run network and workspace folder on the host is taken as left by a worker that is gone.
    /// </summary>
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
