using System.Diagnostics;
using Cade.Adapters.Kafka;
using Cade.Application;
using Cade.Application.Panel.LiveView;
using Cade.Application.Ports.Panel;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Events;
using Cade.Domain.Runs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cade.Tests.Adapters.Kafka;

public sealed class KafkaModuleTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("127.0.0.1:9092", true)]
    public void Publishing_is_registered_only_with_servers(string servers, bool publishes)
    {
        using var provider = Compose(servers);

        var events = provider.GetRequiredService<IRunEvents>();

        Assert.Equal(publishes ? typeof(KafkaRunEvents) : typeof(NoRunEvents), events.GetType());
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("127.0.0.1:9092", true)]
    public void Reading_is_registered_only_with_servers(string servers, bool reads)
    {
        using var provider = Compose(servers);

        var source = provider.GetRequiredService<IRunEventSource>();

        Assert.Equal(reads ? typeof(KafkaRunEventSource) : typeof(NoRunEventSource), source.GetType());
    }

    [Fact]
    public void A_broker_that_is_away_holds_no_caller()
    {
        var logs = new CapturingLoggerProvider();
        var provider = Compose("127.0.0.1:1", logs);
        var events = provider.GetRequiredService<IRunEvents>();
        var run = RunId.Parse("a-20261224101500");
        var text = new string('x', 1024);
        var content = new RunEventContent.Said(text);

        var publishing = Stopwatch.StartNew();
        for (var sequence = 1; sequence <= 20_000; sequence++)
        {
            events.Publish(new RunEvent(run, sequence, DateTimeOffset.UnixEpoch, TraceParent: null, content));
        }

        publishing.Stop();

        var disposing = Stopwatch.StartNew();
        provider.Dispose();
        disposing.Stop();

        Assert.True(publishing.Elapsed < TimeSpan.FromSeconds(2), $"Publishing took {publishing.Elapsed}.");
        Assert.True(disposing.Elapsed < TimeSpan.FromSeconds(5), $"The disposal took {disposing.Elapsed}.");
        var warning = Assert.Single(logs.Entries, entry => entry.StartsWith(nameof(LogLevel.Warning), StringComparison.Ordinal));
        Assert.Contains(run.Value, warning);
        Assert.Contains("Local_QueueFull", warning);
        Assert.DoesNotContain(text, warning);
    }

    private static ServiceProvider Compose(string servers, ILoggerProvider? logs = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cade:Kafka:BootstrapServers"] = servers })
            .Build();
        return new ServiceCollection()
            .AddLogging(logging =>
            {
                if (logs is not null)
                {
                    logging.AddProvider(logs);
                }
            })
            .AddCadeApplication(configuration)
            .AddKafkaRunEvents(configuration)
            .AddCadePanel()
            .AddKafkaRunEventSource(configuration)
            .BuildServiceProvider();
    }
}
