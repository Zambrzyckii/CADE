using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Tests.Support.Journeys;

[SupportedOSPlatform("linux")]
internal sealed class RunningWorker(IHost host) : IAsyncDisposable
{
    private bool _stopped;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Hosts the loops of the services in a host of its own, so the services outlive the worker.
    public static async Task<RunningWorker> StartAsync(IServiceProvider services)
    {
        var loops = services.GetServices<IHostedService>().ToList();
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        foreach (var loop in loops)
        {
            builder.Services.AddSingleton(loop);
        }

        var host = builder.Build();
        await host.StartAsync(Ct);
        return new RunningWorker(host);
    }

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
