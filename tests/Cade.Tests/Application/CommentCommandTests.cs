using Cade.Application.Intake;

namespace Cade.Tests.Application;

public sealed class CommentCommandTests
{
    [Theory]
    [InlineData("/retry", "")]
    [InlineData("/retry use the new API", "use the new API")]
    [InlineData("  /retry\nline two", "line two")]
    public void Retry_takes_the_rest_as_its_hint(string body, string hint)
    {
        Assert.Equal(new RetryCommand(hint), CommentCommand.Parse(body));
    }

    [Fact]
    public void Fix_needs_a_request()
    {
        Assert.Equal(new InvalidCommand("/fix needs a description of the change"), CommentCommand.Parse("/fix"));
        Assert.Equal(new InvalidCommand("/fix needs a description of the change"), CommentCommand.Parse("/fix  \n "));
        Assert.Equal(new FixCommand("shorten it"), CommentCommand.Parse("/fix shorten it"));
    }

    [Fact]
    public void Unknown_slash_word_is_unknown()
    {
        Assert.Equal(new UnknownCommand("/merge"), CommentCommand.Parse("/merge now"));
    }

    [Fact]
    public void Plain_text_is_plain()
    {
        Assert.Equal(new PlainComment("Use option B."), CommentCommand.Parse("  Use option B.\n"));
    }

    [Fact]
    public void Similar_word_is_not_a_command()
    {
        Assert.Equal(new UnknownCommand("/retrying"), CommentCommand.Parse("/retrying"));
        Assert.Equal(new PlainComment("retry please"), CommentCommand.Parse("retry please"));
        Assert.Equal(new PlainComment("please /retry"), CommentCommand.Parse("please /retry"));
    }

    [Fact]
    public void Text_over_8_KiB_is_invalid()
    {
        var atTheLimit = new string('a', CommentCommand.MaxTextBytes);

        Assert.Equal(new PlainComment(atTheLimit), CommentCommand.Parse(atTheLimit));
        Assert.Equal(new InvalidCommand("the comment is over 8 KiB"), CommentCommand.Parse(atTheLimit + "a"));
        Assert.Equal(new InvalidCommand("the comment is over 8 KiB"), CommentCommand.Parse("/retry " + atTheLimit));
        Assert.Equal(new InvalidCommand("the comment is over 8 KiB"), CommentCommand.Parse(new string('é', CommentCommand.MaxTextBytes / 2 + 1)));
    }
}
