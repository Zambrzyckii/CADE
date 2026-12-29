using Cade.Application.Sandbox;

namespace Cade.Tests.Application.Sandbox;

public sealed class ImageReferenceTests
{
    [Theory]
    [InlineData("cade/sandbox:2.1.340", "2.1.340")]
    [InlineData("localhost:5000/cade/sandbox", null)]
    [InlineData("cade/sandbox", null)]
    public void Tag_follows_the_last_colon_after_the_last_slash(string value, string? tag)
    {
        var image = ImageReference.Parse(value);

        Assert.Equal(value, image.Value);
        Assert.Equal(value, image.ToString());
        Assert.Equal(tag, image.Tag);
    }
}
