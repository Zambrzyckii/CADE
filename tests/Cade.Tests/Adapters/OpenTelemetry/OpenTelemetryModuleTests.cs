using Cade.Adapters.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Trace;

namespace Cade.Tests.Adapters.OpenTelemetry;

public sealed class OpenTelemetryModuleTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("http://127.0.0.1:4317", true)]
    public void Export_is_registered_only_with_an_endpoint(string? endpoint, bool registered)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cade:Telemetry:OtlpEndpoint"] = endpoint })
            .Build();

        var services = new ServiceCollection().AddOpenTelemetryExport(configuration);

        Assert.Equal(registered, services.Any(descriptor => descriptor.ServiceType == typeof(TracerProvider)));
        if (!registered)
        {
            Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IHostedService));
        }
    }
}
