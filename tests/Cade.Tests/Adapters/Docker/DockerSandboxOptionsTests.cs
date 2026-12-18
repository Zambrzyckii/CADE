using Cade.Adapters.Docker;
using Microsoft.Extensions.Options;

namespace Cade.Tests.Adapters.Docker;

public sealed class DockerSandboxOptionsTests
{
    [Fact]
    public void Every_broken_rule_is_reported()
    {
        var options = new DockerSandboxOptions { ProxyUrl = "ftp://x", ProxyContainer = " " };

        var result = new DockerSandboxOptionsValidator().Validate(Options.DefaultName, options);

        Assert.Equal(
            [
                "Cade:Docker:ProxyUrl must be an absolute http URL.",
                "Cade:Docker:ProxyContainer must not be empty.",
            ],
            result.Failures);
    }
}
