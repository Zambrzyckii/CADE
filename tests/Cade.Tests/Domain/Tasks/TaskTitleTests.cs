using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain.Tasks;

public sealed class TaskTitleTests
{
    [Theory]
    [InlineData("Fix", "the title must have 3 to 8 words separated by single spaces")]
    [InlineData("fix the login page", "the title must start with an uppercase letter")]
    [InlineData("Fix the login page.", "the title must not end with a period")]
    [InlineData("One two three four five six seven eight nine", "the title must have 3 to 8 words separated by single spaces")]
    public void Invalid_titles_report_the_rule(string title, string rule)
    {
        Assert.False(TaskTitle.TryParse(title, out var parsed, out var reported));

        Assert.Null(parsed);
        Assert.Equal(rule, reported);
    }

    [Fact]
    public void Valid_title_keeps_its_text()
    {
        Assert.Equal("Fix the login page", TaskTitle.Parse("Fix the login page").Value);
    }

    [Theory]
    [InlineData("Fix\nthe bug now")]
    [InlineData("Fix the\tbug now")]
    [InlineData("Fix the bug\u0007 now")]
    [InlineData("Fix the \u202ebug now")]
    [InlineData("Fix the\u200bbug now")]
    [InlineData("Fix the bug\U000E0041 now")]
    public void Control_or_format_character_is_rejected(string title)
    {
        Assert.False(TaskTitle.TryParse(title, out _, out var rule));

        Assert.Contains("control or format characters", rule);
    }

    [Fact]
    public void TaskTitle_rejects_a_trailing_period()
    {
        var error = Assert.Throws<InvalidInputException>(() => TaskTitle.Parse("Fix the login page."));

        Assert.Equal("Task title 'Fix the login page.' is invalid, the title must not end with a period.", error.Message);
    }
}
