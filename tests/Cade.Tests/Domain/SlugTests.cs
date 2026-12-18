using Cade.Domain;

namespace Cade.Tests.Domain;

public sealed class SlugTests
{
    [Theory]
    [InlineData("fix", true)]
    [InlineData("a-1", true)]
    [InlineData("wave-3-migration-probe", true)]
    [InlineData("", false)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("a--b", false)]
    [InlineData("A", false)]
    public void Slug_grammar(string value, bool follows)
    {
        Assert.Equal(follows, Slug.Follows(value));
        Assert.Equal(follows, Slug.TryParse(value, out var slug));
        Assert.Equal(follows ? value : null, slug?.Value);
    }
}
