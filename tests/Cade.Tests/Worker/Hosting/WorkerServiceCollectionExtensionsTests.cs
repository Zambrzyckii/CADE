using Cade.Worker.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Worker.Hosting;

public sealed class WorkerServiceCollectionExtensionsTests
{
    [Fact]
    public void Loops_are_registered_with_a_sixty_second_shutdown_timeout()
    {
        var services = new ServiceCollection().AddWorkerLoops(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();

        var loops = services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
            .Select(descriptor => descriptor.ImplementationType?.Name);

        Assert.Equal(["QueueWorkerService", "ReaperService", "OutboxDispatcherService", "MergeObserverService"], loops);
        Assert.Equal(TimeSpan.FromSeconds(60), provider.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }

    [Fact]
    public void Intake_and_night_loops_follow_the_four_loops_when_a_repository_is_configured()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Cade:Intake:Repositories:0:Repository"] = "owner/name" })
            .Build();
        var services = new ServiceCollection().AddWorkerLoops(configuration);

        var loops = services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
            .Select(descriptor => descriptor.ImplementationType?.Name);

        Assert.Equal(
            [
                "QueueWorkerService", "ReaperService", "OutboxDispatcherService", "MergeObserverService", "IssuePollerService",
                "NightLoopService",
            ],
            loops);
    }

    [Fact]
    public void The_copier_loop_needs_a_repository_and_a_poll_time()
    {
        Assert.DoesNotContain("RepositoryCopierService", LoopsWith(repository: "owner/name", pollSeconds: "0"));
        Assert.Equal("RepositoryCopierService", LoopsWith(repository: "owner/name", pollSeconds: "60")[^1]);
        Assert.DoesNotContain("RepositoryCopierService", LoopsWith(repository: null, pollSeconds: "60"));
    }

    private static List<string?> LoopsWith(string? repository, string pollSeconds)
    {
        var settings = new Dictionary<string, string?> { ["Cade:RepositoryCopy:PollSeconds"] = pollSeconds };
        if (repository is not null)
        {
            settings["Cade:Intake:Repositories:0:Repository"] = repository;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddWorkerLoops(configuration);

        return services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
            .Select(descriptor => descriptor.ImplementationType?.Name)
            .ToList();
    }
}
