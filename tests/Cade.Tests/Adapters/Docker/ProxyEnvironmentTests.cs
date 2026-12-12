using Cade.Adapters.Docker;

namespace Cade.Tests.Adapters.Docker;

public sealed class ProxyEnvironmentTests
{
    [Fact]
    public void Six_variables_with_the_fixed_no_proxy()
    {
        var variables = ProxyEnvironment.For("http://cade-proxy:3128");

        Assert.Equal(6, variables.Count);
        foreach (var name in new[] { "HTTPS_PROXY", "HTTP_PROXY", "https_proxy", "http_proxy" })
        {
            Assert.Equal("http://cade-proxy:3128", variables[name]);
        }

        Assert.Equal("localhost,127.0.0.1", variables["NO_PROXY"]);
        Assert.Equal("localhost,127.0.0.1", variables["no_proxy"]);
        Assert.Equal("localhost,127.0.0.1", ProxyEnvironment.NoProxy);
    }
}
