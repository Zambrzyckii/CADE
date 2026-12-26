using Cade.Application.Verification.Changes;

namespace Cade.Tests.Application.Verification.Changes;

public sealed class ItemListTests
{
    [Fact]
    public void Five_items_are_all_shown()
    {
        Assert.Equal("a, b, c, d, e", ItemList.Format(["a", "b", "c", "d", "e"]));
    }

    [Fact]
    public void More_than_five_items_show_five_and_the_count_of_the_rest()
    {
        Assert.Equal("a, b, c, d, e and 3 more", ItemList.Format(["a", "b", "c", "d", "e", "f", "g", "h"]));
    }

    [Fact]
    public void One_item_over_the_limit_is_counted()
    {
        Assert.Equal("a, b, c, d, e and 1 more", ItemList.Format(["a", "b", "c", "d", "e", "f"]));
    }

    [Fact]
    public void Empty_list_is_empty_text()
    {
        Assert.Equal(string.Empty, ItemList.Format([]));
    }

    [Fact]
    public void Pipe_and_line_breaks_in_an_item_are_replaced()
    {
        Assert.Equal("a?b, c?d?e", ItemList.Format(["a|b", "c\nd\re"]));
    }
}
