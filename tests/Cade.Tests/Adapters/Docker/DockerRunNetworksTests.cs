using Cade.Adapters.Docker;
using Cade.Application.Sandbox.Environments;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerRunNetworksTests
{
    [Fact]
    public void Run_network_is_internal_isolated_and_labelled()
    {
        var run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));

        var parameters = DockerRunNetworks.CreateParameters(RunNetworkName.For(run));

        Assert.Equal("cade-run-t1-20261212120000", parameters.Name);
        Assert.Equal("bridge", parameters.Driver);
        Assert.True(parameters.Internal);
        var option = Assert.Single(parameters.Options);
        Assert.Equal("com.docker.network.bridge.gateway_mode_ipv4", option.Key);
        Assert.Equal("isolated", option.Value);
        var label = Assert.Single(parameters.Labels);
        Assert.Equal("cade.role", label.Key);
        Assert.Equal("run-network", label.Value);
    }

    [Fact]
    public void Filter_selects_the_run_network_role()
    {
        var filter = DockerFilters.Networks();

        Assert.NotNull(filter.Filters);
        var label = Assert.Single(filter.Filters);
        Assert.Equal("label", label.Key);
        Assert.Equal(["cade.role=run-network"], label.Value.Where(entry => entry.Value).Select(entry => entry.Key));
    }
}
