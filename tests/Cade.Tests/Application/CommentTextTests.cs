using System.Text;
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

    private static string Lines(string[] lines) => string.Join('\n', lines);

    [Fact]
    public void Cut_closes_a_fence_it_leaves_open()
    {
        var text = Lines(["intro", "````", .. Enumerable.Repeat("inside the fence", 50)]);

        var cut = CommentText.CutClosingFences(text, 200);

        var lines = cut.Split('\n');
        Assert.True(Encoding.UTF8.GetByteCount(cut) <= 200);
        Assert.Equal("[cut at 200 bytes]", lines[^1]);
        Assert.Equal("````", lines[^2]);
        Assert.Equal(2, lines.Count(line => line == "````"));
    }

    [Fact]
    public void Cut_closes_a_tilde_fence_with_the_same_length()
    {
        var text = Lines(["~~~~~ text", .. Enumerable.Repeat("inside", 50)]);

        var lines = CommentText.CutClosingFences(text, 150).Split('\n');

        Assert.Equal("~~~~~", lines[^2]);
    }

    [Fact]
    public void Cut_adds_no_fence_when_the_kept_text_closed_it()
    {
        var text = Lines(["```", "code", "```", .. Enumerable.Repeat("plain text after the fence", 50)]);

        var lines = CommentText.CutClosingFences(text, 200).Split('\n');

        Assert.Equal(2, lines.Count(line => line == "```"));
        Assert.StartsWith("[cut at", lines[^1], StringComparison.Ordinal);
        Assert.NotEqual("```", lines[^2]);
    }

    [Fact]
    public void Cut_keeps_text_that_fits_and_the_marker_when_nothing_does()
    {
        Assert.Equal("a\nb", CommentText.CutClosingFences("a\nb", 3));
        Assert.Equal("[cut at 0 bytes]", CommentText.CutClosingFences("a\nb", 0));
    }
}
