using System.Globalization;
using Cade.Application.Intake;
using Cade.Application.RepositoryCopy;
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
            if (CopiesRepositories(configuration))
            {
                services.AddHostedService<RepositoryCopierService>();
            }
        }

        services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);
        return services;
    }

    private static bool CopiesRepositories(IConfiguration configuration)
    {
        var value = configuration.GetSection(RepositoryCopyOptions.SectionName)[nameof(RepositoryCopyOptions.PollSeconds)];
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0;
    }
}
