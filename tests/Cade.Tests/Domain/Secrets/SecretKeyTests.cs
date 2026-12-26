using Cade.Domain.Errors;
using Cade.Domain.Secrets;

namespace Cade.Tests.Domain.Secrets;

public sealed class SecretKeyTests
{
    [Fact]
    public void Valid_name_parses()
    {
        var key = SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN");

        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", key.Value);
        Assert.Equal("CLAUDE_CODE_OAUTH_TOKEN", key.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("claude_token")]
    [InlineData("1TOKEN")]
    [InlineData("_TOKEN")]
    [InlineData("TOKEN-X")]
    [InlineData("TOKEN X")]
    [InlineData("TOKEN\n")]
    public void Invalid_names_are_rejected(string name)
    {
        var ex = Assert.Throws<InvalidInputException>(() => SecretKey.Parse(name));

        Assert.Contains(name, ex.Message);
    }

    [Fact]
    public void SecretKey_rejects_lowercase_letters()
    {
        var ex = Assert.Throws<InvalidInputException>(() => SecretKey.Parse("claude_token"));

        Assert.Equal(
            "Secret key 'claude_token' is invalid, it must be uppercase ASCII letters, digits and '_', and start with a letter.",
            ex.Message);
    }
}
