using Cade.Application.Composition;
using Cade.Application.Telemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Cade.Adapters.OpenTelemetry;

public static class OpenTelemetryServiceCollectionExtensions
{
    // Registers no exporter for an empty value, and none for an invalid one, which the validator reports at the start.
    public static IServiceCollection AddOpenTelemetryExport(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<TelemetryOptions, TelemetryOptionsValidator>(configuration, TelemetryOptions.SectionName);

        var value = configuration.GetSection(TelemetryOptions.SectionName)[nameof(TelemetryOptions.OtlpEndpoint)];
        if (!TelemetryOptionsValidator.TryParseEndpoint(value, out var endpoint))
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("cade-worker"))
            .WithTracing(tracing => tracing
                .AddSource(Spans.SourceName)
                .AddOtlpExporter(options => (options.Protocol, options.Endpoint) = (OtlpExportProtocol.Grpc, endpoint)))
            .WithMetrics(metrics => metrics
                .AddMeter(RunMetrics.MeterName)
                .AddOtlpExporter(options => (options.Protocol, options.Endpoint) = (OtlpExportProtocol.Grpc, endpoint)));
        return services;
    }
}
