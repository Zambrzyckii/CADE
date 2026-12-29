using Cade.Adapters.Docker;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerRunNetworksTests
{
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
