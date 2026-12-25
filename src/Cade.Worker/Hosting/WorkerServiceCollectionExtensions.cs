using Cade.Application.Intake;
using Cade.Worker.Hosting.Loops;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cade.Worker.Hosting;

public static class WorkerServiceCollectionExtensions
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(60);

    public static IServiceCollection AddWorkerLoops(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<WorkerFailure>();
        services.AddSingleton<StartupSignal>();
        services.AddHostedService<QueueWorkerService>();
        services.AddHostedService<ReaperService>();
        services.AddHostedService<OutboxDispatcherService>();
        services.AddHostedService<MergeObserverService>();
        if (configuration.GetSection(IntakeOptions.SectionName)
            .GetSection(nameof(IntakeOptions.Repositories)).GetChildren().Any())
        {
            services.AddHostedService<IssuePollerService>();
            services.AddHostedService<NightLoopService>();
        }

        services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);
        return services;
    }
}
