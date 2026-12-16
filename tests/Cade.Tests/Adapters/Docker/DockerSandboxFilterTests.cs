using Cade.Adapters.Docker;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerSandboxFilterTests
{
    [Fact]
    public void Remove_all_filters_on_every_container_role()
    {
        var filters = DockerSandboxRuntime.ContainerFilters();

        Assert.Equal(
            [["cade.role=agent"], ["cade.role=verifier"], ["cade.role=sidecar"], ["cade.role=sandbox"]],
            filters.Select(filter =>
            {
                var label = Assert.Single(filter);
                Assert.Equal("label", label.Key);
                return label.Value.Where(entry => entry.Value).Select(entry => entry.Key).ToArray();
            }));
    }
}
