using Cade.Application.Delivery;
using Cade.Domain.Secrets;

namespace Cade.Tests.Application;

public sealed class SecretScanPolicyTests
{
    [Fact]
    public void Every_registered_secret_and_the_sk_ant_prefix_are_needles()
    {
        var secrets = new SecretSet(
        [
            new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), "test-claude-token"),
            new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), "test-github-token"),
        ]);

        var needles = SecretScanPolicy.NeedlesFor(secrets);

        Assert.Equal(["CLAUDE_CODE_OAUTH_TOKEN", "CADE_GITHUB_TOKEN", "sk-ant- pattern"], needles.Select(n => n.Label));
        Assert.Equal(["test-claude-token", "test-github-token", "sk-ant-"], needles.Select(n => n.Text));
    }
}
