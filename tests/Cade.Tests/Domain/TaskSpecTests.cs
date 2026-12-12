using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain;

public sealed class TaskSpecTests
{
    private const string Source = "Task file 'x.md'";
    private const string Valid = "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n";

    private static readonly TaskId Id = TaskId.Parse("fix-login-page");

    [Fact]
    public void Valid_markdown_gives_id_title_and_whole_body()
    {
        var spec = TaskSpec.Parse(Id, Valid, Source);

        Assert.Equal(Id, spec.Id);
        Assert.Equal("Fix the login page", spec.Title.Value);
        Assert.Equal(Valid, spec.Body);
    }

    [Fact]
    public void First_line_must_be_a_title()
    {
        var ex = Assert.Throws<InvalidInputException>(() => TaskSpec.Parse(Id, "Fix the login page\n", Source));

        Assert.Contains("the first line must be '# <Title>'", ex.Message);
    }

    [Theory]
    [InlineData("## Goal")]
    [InlineData("## Acceptance criteria")]
    public void Missing_heading_is_named(string heading)
    {
        var markdown = Valid.Replace(heading, "## Other", StringComparison.Ordinal);

        var ex = Assert.Throws<InvalidInputException>(() => TaskSpec.Parse(Id, markdown, Source));

        Assert.Contains(heading, ex.Message);
    }

    [Fact]
    public void Message_starts_with_the_source()
    {
        var ex = Assert.Throws<InvalidInputException>(() => TaskSpec.Parse(Id, "# Fix\n", Source));

        Assert.StartsWith("Task file 'x.md' is invalid, ", ex.Message);
    }
}
