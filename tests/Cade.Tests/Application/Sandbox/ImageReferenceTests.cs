using Cade.Application.Sandbox;
using Cade.Domain.Errors;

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

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("cade/sandbox :1")]
    public void Empty_or_spaced_references_are_rejected(string value)
    {
        Assert.Throws<InvalidInputException>(() => ImageReference.Parse(value));
    }

    [Fact]
    public void ImageReference_rejects_a_space()
    {
        var error = Assert.Throws<InvalidInputException>(() => ImageReference.Parse("cade/sandbox :1"));

        Assert.Equal("Image reference 'cade/sandbox :1' is invalid, it must not be empty or contain whitespace.", error.Message);
    }
}
