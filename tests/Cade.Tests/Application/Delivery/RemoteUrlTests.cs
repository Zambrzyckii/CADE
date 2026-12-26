using Cade.Application.Delivery;
using Cade.Domain.Errors;

namespace Cade.Tests.Application.Delivery;

public sealed class RemoteUrlTests
{
    [Fact]
    public void Valid_url_parses()
    {
        var url = RemoteUrl.Parse("https://github.com/acme/widgets.git");

        Assert.Equal("https://github.com/acme/widgets.git", url.Value);
        Assert.Equal("https://github.com/acme/widgets.git", url.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("https://github.com/acme/wid gets.git")]
    public void Empty_or_spaced_urls_are_rejected(string value)
    {
        Assert.Throws<InvalidInputException>(() => RemoteUrl.Parse(value));
    }
}
