using Cade.Domain.Secrets;

namespace Cade.Tests.Domain;

public sealed class SecretSetTests
{
    private static readonly SecretKey Claude = SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN");
    private static readonly SecretKey GitHub = SecretKey.Parse("CADE_GITHUB_TOKEN");

    private static SecretSet Both() => new([new Secret(Claude, "claude-value"), new Secret(GitHub, "github-value")]);

    [Fact]
    public void Redact_replaces_every_value()
    {
        Assert.Equal("a *** b ***", Both().Redact("a claude-value b github-value"));
    }

    [Fact]
    public void Redact_masks_a_value_that_contains_another_whole()
    {
        var set = new SecretSet([new Secret(Claude, "abc"), new Secret(GitHub, "abcdef")]);

        var redacted = set.Redact("token abcdef end");

        Assert.Equal("token *** end", redacted);
        Assert.DoesNotContain("def", redacted);
    }

    [Fact]
    public void Get_returns_the_registered_secret()
    {
        Assert.Equal("github-value", Both().Get(GitHub).Value);
    }

    [Fact]
    public void Get_of_an_unregistered_key_names_the_key()
    {
        var set = new SecretSet([new Secret(Claude, "claude-value")]);

        var ex = Assert.Throws<InvalidOperationException>(() => set.Get(GitHub));

        Assert.Contains("CADE_GITHUB_TOKEN", ex.Message);
    }

    [Fact]
    public void Repeated_key_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new SecretSet([new Secret(Claude, "a"), new Secret(Claude, "b")]));
    }

    [Fact]
    public void ToString_hides_the_values()
    {
        Assert.Equal("SecretSet(***)", Both().ToString());
    }
}
