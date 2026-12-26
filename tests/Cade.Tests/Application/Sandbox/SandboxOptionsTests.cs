using Cade.Application.Sandbox;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Application.Sandbox;

public sealed class SandboxOptionsTests
{
    [Fact]
    public void Every_broken_rule_is_reported()
    {
        var options = new SandboxOptions { Image = "cade/sandbox 2.1.340", MemoryBytes = 0, Cpus = double.NaN };

        var result = new SandboxOptionsValidator().Validate(Options.DefaultName, options);

        Assert.Equal(
            [
                "Cade:Sandbox:Image must be a valid image reference.",
                "Cade:Sandbox:MemoryBytes must be above 0.",
                "Cade:Sandbox:Cpus must be above 0.",
            ],
            result.Failures);
    }
}
