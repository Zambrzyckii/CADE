using System.Text;
using Cade.Application.Intake.PostedComments;

namespace Cade.Tests.Application.Intake.PostedComments;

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

    [Theory]
    [InlineData("/merge", "`/merge`")]
    [InlineData("/a`b", "``/a`b``")]
    [InlineData("/a``b`c", "```/a``b`c```")]
    [InlineData("`/a", "`` `/a ``")]
    [InlineData("/a`", "`` /a` ``")]
    public void Inline_code_is_longer_than_any_backtick_run(string text, string expected)
    {
        Assert.Equal(expected, CommentText.InlineCode(text));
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
        var text = "aaaaaaaaaa\nbbbbbbbbbb\ncccccccccc";

        Assert.Equal(text, CommentText.Cut(text, 32));
        Assert.Equal("aaaaaaaaaa\n[cut at 30 bytes]", CommentText.Cut(text, 30));
        Assert.Equal("aaaaaaaaaa\nbbbbbbbbbb\n[cut at 40 bytes]", CommentText.Cut(text + "\ndddddddddd", 40));
        Assert.Equal("[cut at 27 bytes]", CommentText.Cut(text, 27));
    }

    [Fact]
    public void Cut_never_returns_more_than_the_limit()
    {
        var text = string.Join('\n', Enumerable.Repeat("żółć gęślą jaźń", 20));

        for (var limit = 0; limit <= 300; limit++)
        {
            var cut = CommentText.Cut(text, limit);

            Assert.True(Encoding.UTF8.GetByteCount(cut) <= limit, $"limit {limit}");
            Assert.DoesNotContain('\uFFFD', cut);
        }
    }
}
