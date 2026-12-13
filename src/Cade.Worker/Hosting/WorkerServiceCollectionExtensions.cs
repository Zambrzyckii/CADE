using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Worker.Hosting;

public static class WorkerServiceCollectionExtensions
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(60);

    public static IServiceCollection AddWorkerLoops(this IServiceCollection services)
    {
        services.AddSingleton<WorkerFailure>();
        services.AddHostedService<QueueWorkerService>();
        services.AddHostedService<ReaperService>();
        services.AddHostedService<OutboxService>();
        services.AddHostedService<MergeObserverService>();
        services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);
        return services;
    }
}
