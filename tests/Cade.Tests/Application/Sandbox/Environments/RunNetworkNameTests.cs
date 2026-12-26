using Cade.Application.Sandbox.Environments;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Sandbox.Environments;

public sealed class RunNetworkNameTests
{
    [Fact]
    public void Network_is_named_after_the_run()
    {
        var run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));

        var name = RunNetworkName.For(run);

        Assert.Equal("cade-run-t1-20261212120000", name.Value);
        Assert.Equal("cade-run-t1-20261212120000", name.ToString());
    }
}
