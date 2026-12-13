using Cade.Worker.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Worker;

public sealed class WorkerServiceCollectionExtensionsTests
{
    [Fact]
    public void Loops_are_registered_with_a_sixty_second_shutdown_timeout()
    {
        var services = new ServiceCollection().AddWorkerLoops();
        using var provider = services.BuildServiceProvider();

        var loops = services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
            .Select(descriptor => descriptor.ImplementationType?.Name);

        Assert.Equal(["QueueWorkerService", "ReaperService", "OutboxService", "MergeObserverService"], loops);
        Assert.Equal(TimeSpan.FromSeconds(60), provider.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }
}
