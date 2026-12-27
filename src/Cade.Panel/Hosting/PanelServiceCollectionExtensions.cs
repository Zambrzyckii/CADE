using Cade.Adapters.Kafka;
using Cade.Adapters.Local;
using Cade.Adapters.Postgres;
using Cade.Application;
using Cade.Application.Composition;
using Cade.Panel.Security;

namespace Cade.Panel.Hosting;

public static class PanelServiceCollectionExtensions
{
    public static IServiceCollection AddPanel(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<PanelOptions, PanelOptionsValidator>(configuration, PanelOptions.SectionName);
        services
            .AddCadePanel()
            .AddFileStorage(configuration)
            .AddPostgres(configuration)
            .AddKafkaRunEventSource(configuration);
        services.AddSingleton<FailureText>();
        services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
        services.AddHostedService<RunEventReaderService>();
        return services;
    }
}
