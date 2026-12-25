using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Errors;

namespace Cade.Tests.Application.Sandbox.Mounts;

public sealed class HandoffLocationTests
{
    [Fact]
    public void Handoff_location_must_be_rooted()
    {
        var error = Assert.Throws<InvalidInputException>(() => HandoffLocation.Parse("runs/r1/handoff"));

        Assert.Equal("Handoff location 'runs/r1/handoff' is invalid, it must be an absolute path.", error.Message);
        Assert.Equal("/data/runs/r1/handoff", HandoffLocation.Parse("/data/runs/r1/handoff").Value);
    }
}
