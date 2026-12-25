using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain.Tasks;

public sealed class TaskIdTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("fix-login-page")]
    [InlineData("update-2-files")]
    public void Valid_ids_parse(string value)
    {
        Assert.Equal(value, TaskId.Parse(value).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Fix")]
    [InlineData("fix_login")]
    [InlineData("-fix")]
    [InlineData("fix-")]
    [InlineData("fix--login")]
    [InlineData("fix login")]
    [InlineData("zażółć")]
    public void Invalid_ids_are_rejected(string value)
    {
        var ex = Assert.Throws<InvalidInputException>(() => TaskId.Parse(value));

        Assert.Contains(value, ex.Message);
    }

    [Fact]
    public void Trailing_newline_is_rejected()
    {
        Assert.Throws<InvalidInputException>(() => TaskId.Parse("fix-login\n"));
    }

    [Fact]
    public void TaskId_rejects_uppercase_letters()
    {
        var ex = Assert.Throws<InvalidInputException>(() => TaskId.Parse("Fix"));

        Assert.Equal("Task id 'Fix' is invalid, it must be lowercase words joined by '-'.", ex.Message);
    }
}
