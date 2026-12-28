using Cade.Domain.Errors;
using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Tests.Domain.Runs.AgentDocuments;

public sealed class PictureNameTests
{
    private const string Ending = ".png";

    [Theory]
    [InlineData("paging.png", PictureFormat.Png)]
    [InlineData("a-1_b.jpeg", PictureFormat.Jpeg)]
    [InlineData("p.jpg", PictureFormat.Jpeg)]
    [InlineData("shot2.gif", PictureFormat.Gif)]
    [InlineData("x.webp", PictureFormat.WebP)]
    public void A_plain_name_parses(string value, PictureFormat format)
    {
        Assert.True(PictureName.TryParse(value, out var name, out _));
        Assert.Equal(value, name.Value);
        Assert.Equal(format, name.Format);
    }

    [Fact]
    public void Any_other_name_is_refused()
    {
        var tooLong = new string('a', PictureName.MaxLength + 1 - Ending.Length) + Ending;
        string[] values =
        [
            "", "Paging.png", "paging.PNG", "a.b.png", ".png", "paging", "paging.", "paging.svg", "../a.png", "a/b.png",
            "a b.png", "-a.png", "zażółć.png", "paging.png\n", tooLong,
        ];

        Assert.All(values, AssertRefused);
    }

    private static void AssertRefused(string value)
    {
        Assert.False(PictureName.TryParse(value, out _, out var rule));
        Assert.NotNull(rule);

        var error = Assert.Throws<InvalidInputException>(() => PictureName.Parse(value));

        Assert.Equal($"Picture name '{value}' is invalid, {rule}.", error.Message);
    }
}
