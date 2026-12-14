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
    public void Cut_keeps_text_that_fits_and_returns_nothing_when_not_even_the_marker_fits()
    {
        Assert.Equal("a\nb", CommentText.CutClosingFences("a\nb", 3));
        Assert.Equal("", CommentText.CutClosingFences("a\nb", 0));
        Assert.Equal("", CommentText.CutClosingFences("abcdefghij", 5));
    }

    [Fact]
    public void Cut_closes_an_indented_fence_at_its_indent()
    {
        var text = Lines(["1. Steps", "   ```sh", .. Enumerable.Repeat("   inside the fence", 50)]);

        var lines = CommentText.CutClosingFences(text, 200).Split('\n');

        Assert.StartsWith("[cut at", lines[^1], StringComparison.Ordinal);
        Assert.Equal("   ```", lines[^2]);
    }

    [Fact]
    public void Cut_tracks_a_fence_opened_after_a_bare_carriage_return()
    {
        var text = "intro\r```\r" + string.Concat(Enumerable.Repeat("inside\r", 50));

        var lines = CommentText.CutClosingFences(text, 150).Split('\n');

        Assert.Equal("```", lines[^2]);
        Assert.Equal(2, lines.Count(line => line == "```"));
    }

    [Fact]
    public void Fence_followed_by_a_no_break_space_is_not_a_closing_fence()
    {
        var text = Lines(["```", "code", "```\u00A0", .. Enumerable.Repeat("more text in the fence", 50)]);

        var lines = CommentText.CutClosingFences(text, 200).Split('\n');

        Assert.Equal("```", lines[^2]);
        Assert.Equal(2, lines.Count(line => line == "```"));
    }

    [Theory]
    [InlineData("- ```sh\n  make\n  ```\nafter")]
    [InlineData("1. ~~~sh\n   make\n   ~~~\nafter")]
    [InlineData("```\ncode")]
    public void Text_that_fits_is_returned_unchanged(string text)
    {
        Assert.Equal(text, CommentText.CutClosingFences(text, 200));
    }

    [Fact]
    public void Cut_after_a_closed_list_item_fence_adds_no_fence()
    {
        var text = Lines(["- ```sh", "  make", "  ```", .. Enumerable.Repeat("plain text after the fence", 50)]);

        var lines = CommentText.CutClosingFences(text, 200).Split('\n');

        Assert.StartsWith("[cut at", lines[^1], StringComparison.Ordinal);
        Assert.Equal(1, lines.Count(line => line == "  ```"));
        Assert.NotEqual("  ```", lines[^2]);
    }

    [Fact]
    public void Cut_inside_a_list_item_fence_closes_it_at_its_column()
    {
        var text = Lines(["1. ~~~sh", .. Enumerable.Repeat("   make", 50)]);

        var lines = CommentText.CutClosingFences(text, 200).Split('\n');

        Assert.Equal("   ~~~", lines[^2]);
    }
}
