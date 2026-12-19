using Cade.Application;

namespace Cade.Tests.Application;

public sealed class TextTests
{
    private const string Smile = "\U0001F600";

    [Fact]
    public void Shorten_marker_names_the_budget()
    {
        Assert.Equal(new string('x', 22) + " [cut at 40 bytes]", Text.Shorten(new string('x', 100), 40));
        Assert.Equal(new string('x', 12) + " [cut at 30 bytes]", Text.Shorten(new string('x', 100), 30));
    }

    [Fact]
    public void Shorten_keeps_a_surrogate_pair_whole()
    {
        var text = "a" + string.Concat(Enumerable.Repeat(Smile, 10));

        Assert.Equal("a" + string.Concat(Enumerable.Repeat(Smile, 5)) + " [cut at 40 bytes]", Text.Shorten(text, 40));
    }

    [Fact]
    public void First_line_keeps_a_surrogate_pair_whole()
    {
        Assert.Equal("a" + Smile, Text.FirstLine("a" + Smile + Smile + "\nsecond line", 4));
    }

    [Fact]
    public void One_line_replaces_every_control_character()
    {
        Assert.Equal("a b c d e f g", Text.OneLine("a\tb\rc\nd\0e\u007Ff\u0085g"));
    }
}
