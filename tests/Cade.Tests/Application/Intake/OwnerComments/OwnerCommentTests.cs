using Cade.Application.Intake.OwnerComments;

namespace Cade.Tests.Application.Intake.OwnerComments;

public sealed class OwnerCommentTests
{
    [Theory]
    [InlineData("/retry", "")]
    [InlineData("/retry use the new API", "use the new API")]
    [InlineData("  /retry\nline two", "line two")]
    public void Retry_takes_the_rest_as_its_hint(string body, string hint)
    {
        Assert.Equal(new RetryComment(hint), OwnerComment.Parse(body));
    }

    [Fact]
    public void Fix_needs_a_request()
    {
        Assert.Equal(new InvalidComment("/fix needs a description of the change"), OwnerComment.Parse("/fix"));
        Assert.Equal(new InvalidComment("/fix needs a description of the change"), OwnerComment.Parse("/fix  \n "));
        Assert.Equal(new FixComment("shorten it"), OwnerComment.Parse("/fix shorten it"));
    }

    [Fact]
    public void Unknown_slash_word_is_unknown()
    {
        Assert.Equal(new UnknownComment("/merge"), OwnerComment.Parse("/merge now"));
    }

    [Fact]
    public void Plain_text_is_plain()
    {
        Assert.Equal(new PlainComment("Use option B."), OwnerComment.Parse("  Use option B.\n"));
    }

    [Fact]
    public void Similar_word_is_not_a_command()
    {
        Assert.Equal(new UnknownComment("/retrying"), OwnerComment.Parse("/retrying"));
        Assert.Equal(new PlainComment("retry please"), OwnerComment.Parse("retry please"));
        Assert.Equal(new PlainComment("please /retry"), OwnerComment.Parse("please /retry"));
    }

    [Fact]
    public void Text_over_8_KiB_is_invalid()
    {
        var atTheLimit = new string('a', OwnerComment.MaxTextBytes);

        Assert.Equal(new PlainComment(atTheLimit), OwnerComment.Parse(atTheLimit));
        Assert.Equal(new InvalidComment("the comment is over 8 KiB"), OwnerComment.Parse(atTheLimit + "a"));
        Assert.Equal(new InvalidComment("the comment is over 8 KiB"), OwnerComment.Parse("/retry " + atTheLimit));
        Assert.Equal(
            new InvalidComment("the comment is over 8 KiB"),
            OwnerComment.Parse(new string('é', OwnerComment.MaxTextBytes / 2 + 1)));
    }
}
