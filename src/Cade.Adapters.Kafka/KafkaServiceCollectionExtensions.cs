using Cade.Application.Composition;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Adapters.Kafka;

public static class KafkaServiceCollectionExtensions
{
    public static IServiceCollection AddKafkaRunEvents(this IServiceCollection services, IConfiguration configuration)
    {
        if (services.AddKafkaOptions(configuration))
        {
            services.Replace(ServiceDescriptor.Singleton<IRunEvents, KafkaRunEvents>());
        }

        return services;
    }

    public static IServiceCollection AddKafkaRunEventSource(this IServiceCollection services, IConfiguration configuration)
    {
        if (services.AddKafkaOptions(configuration))
        {
            services.Replace(ServiceDescriptor.Singleton<IRunEventSource, KafkaRunEventSource>());
        }

        return services;
    }

    private static bool AddKafkaOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<KafkaOptions, KafkaOptionsValidator>(configuration, KafkaOptions.SectionName);

        var servers = configuration.GetSection(KafkaOptions.SectionName)[nameof(KafkaOptions.BootstrapServers)];
        return KafkaOptionsValidator.IsServerList(servers);
    }
}
