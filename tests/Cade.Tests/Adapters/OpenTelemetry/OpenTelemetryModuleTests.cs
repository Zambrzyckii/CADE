using System.Diagnostics;
using Cade.Adapters.OpenTelemetry;
using Cade.Application.Ports;
using Cade.Application.Telemetry;
using Cade.Domain.Tasks.Lifecycle;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Cade.Tests.Adapters.OpenTelemetry;

public sealed class OpenTelemetryModuleTests
{
    [Theory]
    [InlineData("", "0", false)]
    [InlineData("http://127.0.0.1:1", "0", true)]
    [InlineData("", "1", true)]
    [InlineData("http://127.0.0.1:1", "1", true)]
    public void The_sdk_is_registered_for_an_endpoint_or_a_store(string endpoint, string days, bool registered)
    {
        var store = new ScriptedSpanStore((_, _) => Task.CompletedTask);
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ISpanStore>(store)
            .AddOpenTelemetryExport(Configuration(endpoint, days));

        Assert.Equal(registered, services.Any(descriptor => descriptor.ServiceType == typeof(TracerProvider)));
        Assert.Equal(endpoint.Length > 0, services.Any(descriptor => descriptor.ServiceType == typeof(MeterProvider)));
        if (!registered)
        {
            Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
        }

        var provider = services.BuildServiceProvider();
        provider.GetService<TracerProvider>();
        using (Spans.StartStage(TaskState.Running))
        {
        }

        provider.Dispose();

        Assert.Equal(days == "1", store.Batches.Count > 0);
    }

    [Fact]
    public void A_stop_waits_no_longer_than_the_grace()
    {
        var never = new TaskCompletionSource();
        var store = new ScriptedSpanStore((_, _) => never.Task);
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ISpanStore>(store)
            .AddOpenTelemetryExport(Configuration(endpoint: "", days: "1"));
        var provider = services.BuildServiceProvider();
        provider.GetRequiredService<TracerProvider>();
        using (Spans.StartStage(TaskState.Running))
        {
        }

        var watch = Stopwatch.StartNew();
        provider.Dispose();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"The stop took {watch.Elapsed}.");
        Assert.NotEmpty(store.Batches);
    }

    private static IConfiguration Configuration(string endpoint, string days) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Cade:Telemetry:OtlpEndpoint"] = endpoint,
                ["Cade:Spans:RetentionDays"] = days,
            })
            .Build();
}
