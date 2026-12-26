using Cade.Domain.Secrets;

namespace Cade.Tests.Domain.Secrets;

public sealed class SecretTests
{
    private static readonly SecretKey Key = SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN");

    [Fact]
    public void ToString_hides_the_value()
    {
        var secret = new Secret(Key, "v");

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN(***)", secret.ToString());
        Assert.DoesNotContain("v", secret.ToString());
    }

    [Fact]
    public void Empty_value_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new Secret(Key, ""));
    }
}
