using Cade.Application.Composition;
using Cade.Application.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Cade.Adapters.Kafka;

public static class KafkaServiceCollectionExtensions
{
    // Leaves the default of the port in place for an empty value, and for an invalid one, which the validator reports
    // at the start.
    public static IServiceCollection AddKafkaRunEvents(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<KafkaOptions, KafkaOptionsValidator>(configuration, KafkaOptions.SectionName);

        var servers = configuration.GetSection(KafkaOptions.SectionName)[nameof(KafkaOptions.BootstrapServers)];
        if (!KafkaOptionsValidator.IsServerList(servers))
        {
            return services;
        }

        services.Replace(ServiceDescriptor.Singleton<IRunEvents, KafkaRunEvents>());
        return services;
    }
}
