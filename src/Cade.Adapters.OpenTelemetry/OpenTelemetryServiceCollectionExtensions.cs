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
    /// <summary>
    /// Below the 10 seconds of the SDK, as a stop of the worker waits this long for an endpoint that accepts and never answers.
    /// </summary>
    private const int ExportTimeoutMilliseconds = 3000;

    /// <summary>No exporter for an empty or invalid endpoint, and the validator reports the invalid one at the start.</summary>
    public static IServiceCollection AddOpenTelemetryExport(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<TelemetryOptions, TelemetryOptionsValidator>(configuration, TelemetryOptions.SectionName);

        var value = configuration.GetSection(TelemetryOptions.SectionName)[nameof(TelemetryOptions.OtlpEndpoint)];
        if (!TelemetryOptionsValidator.TryParseEndpoint(value, out var endpoint))
        {
            return services;
        }

        Action<OtlpExporterOptions> configureExporter = options =>
            (options.Protocol, options.Endpoint, options.TimeoutMilliseconds) =
                (OtlpExportProtocol.Grpc, endpoint, ExportTimeoutMilliseconds);

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("cade-worker", autoGenerateServiceInstanceId: false))
            .WithTracing(tracing => tracing
                .AddSource(Spans.SourceName)
                .AddOtlpExporter(configureExporter))
            .WithMetrics(metrics => metrics
                .AddMeter(RunMetrics.MeterName)
                .AddOtlpExporter(configureExporter));
        return services;
    }
}
