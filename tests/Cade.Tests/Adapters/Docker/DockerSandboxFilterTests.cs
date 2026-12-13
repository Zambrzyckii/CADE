using Cade.Adapters.Docker;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerSandboxFilterTests
{
    [Fact]
    public void Remove_all_filters_on_the_sandbox_label()
    {
        var filter = DockerSandboxRuntime.SandboxFilter();

        var label = Assert.Single(filter);
        Assert.Equal("label", label.Key);
        Assert.Equal(["cade.role=sandbox"], label.Value.Where(entry => entry.Value).Select(entry => entry.Key));
    }
}
