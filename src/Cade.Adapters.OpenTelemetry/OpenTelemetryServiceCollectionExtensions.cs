using System.Diagnostics;
using Cade.Adapters.OpenTelemetry.SpanExport;
using Cade.Application.Composition;
using Cade.Application.Ports;
using Cade.Application.Telemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Cade.Adapters.OpenTelemetry;

public static class OpenTelemetryServiceCollectionExtensions
{
    // Below the 10 seconds of the SDK, as a stop of the worker waits this long for an endpoint that accepts and never answers.
    private const int ExportTimeoutMilliseconds = 3000;

    public static IServiceCollection AddOpenTelemetryExport(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<TelemetryOptions, TelemetryOptionsValidator>(configuration, TelemetryOptions.SectionName);

        var value = configuration.GetSection(TelemetryOptions.SectionName)[nameof(TelemetryOptions.OtlpEndpoint)];
        var hasEndpoint = TelemetryOptionsValidator.TryParseEndpoint(value, out var endpoint);
        var keepsSpans = KeptDays(configuration) > 0;
        if (!hasEndpoint && !keepsSpans)
        {
            return services;
        }

        var telemetry = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("cade-worker", autoGenerateServiceInstanceId: false))
            .WithTracing(tracing => tracing.AddSource(Spans.SourceName));

        if (keepsSpans)
        {
            telemetry.WithTracing(tracing => tracing.AddProcessor(StoreProcessor));
        }

        if (hasEndpoint)
        {
            AddOtlpExport(telemetry, endpoint!);
        }

        return services;
    }

    private static int KeptDays(IConfiguration configuration)
    {
        var value = configuration.GetSection(SpanStoreOptions.SectionName)[nameof(SpanStoreOptions.RetentionDays)];
        return SpanStoreOptionsValidator.TryParseDays(value, out var days) ? days : 0;
    }

    private static BaseProcessor<Activity> StoreProcessor(IServiceProvider provider)
    {
        var exporter = new SpanStoreExporter(
            provider.GetRequiredService<ISpanStore>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<SpanStoreExporter>>());

        return new BatchActivityExportProcessor(exporter);
    }

    private static void AddOtlpExport(IOpenTelemetryBuilder telemetry, Uri endpoint)
    {
        Action<OtlpExporterOptions> configureExporter = options =>
            (options.Protocol, options.Endpoint, options.TimeoutMilliseconds) =
                (OtlpExportProtocol.Grpc, endpoint, ExportTimeoutMilliseconds);

        telemetry
            .WithTracing(tracing => tracing.AddOtlpExporter(configureExporter))
            .WithMetrics(metrics => metrics
                .AddMeter(RunMetrics.MeterName)
                .AddOtlpExporter(configureExporter));
    }
}
