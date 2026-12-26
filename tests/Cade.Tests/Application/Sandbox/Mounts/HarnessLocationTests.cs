using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Errors;

namespace Cade.Tests.Application.Sandbox.Mounts;

public sealed class HarnessLocationTests
{
    [Fact]
    public void Harness_location_must_be_rooted()
    {
        var error = Assert.Throws<InvalidInputException>(() => HarnessLocation.Parse("harness"));

        Assert.Equal("Harness location 'harness' is invalid, it must be an absolute path.", error.Message);
        Assert.Equal("/srv/harness", HarnessLocation.Parse("/srv/harness").Value);
    }
}
