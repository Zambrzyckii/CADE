using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain;

public sealed class TaskSpecTests
{
    private const string Source = "Task file 'x.md'";
    private const string Valid =
        "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";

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

    [Fact]
    public void Kind_is_read_from_its_section()
    {
        var spec = TaskSpec.Parse(Id, With("## Kind\n\n feature \n"), Source);

        Assert.Equal(TaskKind.Feature, spec.Kind);
    }

    [Fact]
    public void Missing_kind_is_rejected()
    {
        var ex = Assert.Throws<InvalidInputException>(() => TaskSpec.Parse(Id, With(""), Source));

        Assert.Contains("## Kind", ex.Message);
    }

    [Theory]
    [InlineData("Feature")]
    [InlineData("bug")]
    [InlineData("")]
    public void Unknown_kind_is_rejected(string kind)
    {
        var ex = Assert.Throws<InvalidInputException>(() => TaskSpec.Parse(Id, With($"## Kind\n{kind}\n"), Source));

        Assert.Contains("spec, feature, fix, chore", ex.Message);
    }

    [Fact]
    public void Dependencies_are_read_in_order()
    {
        var spec = TaskSpec.Parse(Id, With("## Kind\nfix\n\n## Depends on\n- b-task\n- a-task\n"), Source);

        Assert.Equal([TaskId.Parse("b-task"), TaskId.Parse("a-task")], spec.DependsOn);
    }

    [Fact]
    public void Task_without_dependencies_has_an_empty_list()
    {
        var spec = TaskSpec.Parse(Id, Valid, Source);

        Assert.Empty(spec.DependsOn);
        Assert.Null(spec.Parent);
    }

    [Theory]
    [InlineData("b-task")]
    [InlineData("- B-Task")]
    [InlineData("* b-task")]
    public void Malformed_dependency_line_is_rejected(string line)
    {
        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(Id, With($"## Kind\nfix\n\n## Depends on\n{line}\n"), Source));

        Assert.Contains("each dependency must be a line '- <task id>'", ex.Message);
    }

    [Fact]
    public void Repeated_dependency_is_rejected()
    {
        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(Id, With("## Kind\nfix\n\n## Depends on\n- b-task\n- b-task\n"), Source));

        Assert.Contains("dependency 'b-task' is listed twice", ex.Message);
    }

    [Fact]
    public void Self_dependency_is_rejected()
    {
        var self = TaskId.Parse("t1");

        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(self, With("## Kind\nfix\n\n## Depends on\n- t1\n"), Source));

        Assert.Contains("a task cannot depend on itself", ex.Message);
    }

    [Theory]
    [InlineData("## Depends On")]
    [InlineData("## depends on")]
    [InlineData("## Depends on ")]
    [InlineData("## Depends On\t")]
    public void Dependencies_heading_ignores_case_and_trailing_whitespace(string heading)
    {
        var spec = TaskSpec.Parse(Id, With($"## Kind\nfix\n\n{heading}\n- b-task\n"), Source);

        Assert.Equal([TaskId.Parse("b-task")], spec.DependsOn);
    }

    [Theory]
    [InlineData("## PARENT")]
    [InlineData("## Parent ")]
    public void Parent_heading_ignores_case_and_trailing_whitespace(string heading)
    {
        var spec = TaskSpec.Parse(Id, With($"## Kind\nfix\n\n{heading}\np1\n"), Source);

        Assert.Equal(TaskId.Parse("p1"), spec.Parent);
    }

    [Theory]
    [InlineData("## kind ")]
    [InlineData("## KIND")]
    public void Required_heading_ignores_case_and_trailing_whitespace(string heading)
    {
        var spec = TaskSpec.Parse(Id, With($"{heading}\nfix\n"), Source);

        Assert.Equal(TaskKind.Fix, spec.Kind);
    }

    [Fact]
    public void Parent_is_read_and_cannot_be_a_dependency()
    {
        var spec = TaskSpec.Parse(Id, With("## Kind\nfix\n\n## Parent\np1\n"), Source);

        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(Id, With("## Kind\nfix\n\n## Parent\np1\n\n## Depends on\n- p1\n"), Source));

        Assert.Equal(TaskId.Parse("p1"), spec.Parent);
        Assert.Contains("the parent cannot be a dependency", ex.Message);
    }

    private static string With(string sections) =>
        Valid.Replace("## Kind\nchore\n", sections, StringComparison.Ordinal);
}
