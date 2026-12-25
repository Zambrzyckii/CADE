using Cade.Application.Composition;
using Cade.Application.Ports;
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

    // False for an empty value and for an invalid one, which the validator reports at the start. The caller then leaves
    // the default of its port in place.
    private static bool AddKafkaOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<KafkaOptions, KafkaOptionsValidator>(configuration, KafkaOptions.SectionName);

        var servers = configuration.GetSection(KafkaOptions.SectionName)[nameof(KafkaOptions.BootstrapServers)];
        return KafkaOptionsValidator.IsServerList(servers);
    }
}
