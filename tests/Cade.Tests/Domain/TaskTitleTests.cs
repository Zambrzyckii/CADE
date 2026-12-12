using Cade.Domain.Tasks;

namespace Cade.Tests.Domain;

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
}
