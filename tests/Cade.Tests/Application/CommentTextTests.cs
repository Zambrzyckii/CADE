using Cade.Application.Intake;

namespace Cade.Tests.Application;

public sealed class CommentTextTests
{
    [Fact]
    public void Fence_is_longer_than_any_backtick_run()
    {
        var fenced = CommentText.Fenced("before ```` after\n``` short");

        var lines = fenced.Split('\n');
        Assert.Equal("`````text", lines[0]);
        Assert.Equal("`````", lines[^1]);
    }

    [Fact]
    public void Short_text_gets_three_backticks()
    {
        Assert.Equal("```text\nhello\n```", CommentText.Fenced("hello"));
    }

    [Fact]
    public void Fence_lines_stand_alone()
    {
        var lines = CommentText.Fenced("one\ntwo", "diff").Split('\n');

        Assert.Equal(["```diff", "one", "two", "```"], lines);
    }

    [Fact]
    public void Cut_keeps_whole_lines_within_the_limit()
    {
        var text = "aaaa\nbbbb\ncccc";

        var cut = CommentText.Cut(text, 10);

        Assert.Equal("aaaa\nbbbb\n[cut at 10 bytes]", cut);
        Assert.Equal(text, CommentText.Cut(text, 14));
        Assert.Equal("[cut at 3 bytes]", CommentText.Cut(text, 3));
    }
}
