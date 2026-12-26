using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting;
using static Cade.Tests.Worker.Hosting.WorkerHostTests;

namespace Cade.Tests.Worker.Hosting;

[SupportedOSPlatform("linux")]
internal sealed class RunningWorker(IHost host) : IAsyncDisposable
{
    private bool _stopped;

    public async Task StopAsync()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        await host.StopAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        host.Dispose();
    }
}
