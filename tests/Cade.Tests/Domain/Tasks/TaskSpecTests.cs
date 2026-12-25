using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain.Tasks;

public sealed class TaskSpecTests
{
    private const string Source = "Task file 'x.md'";
    private const string Valid =
        "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";

    private const string IssueTitle = "# Add the health module now\n\n";

    private static readonly TaskId Id = TaskId.Parse("fix-login-page");
    private static readonly TaskId IssueId = TaskId.Parse("claushh-issue-20");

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
    [InlineData("### Depends on")]
    [InlineData("### DEPENDS ON ")]
    public void Dependencies_heading_ignores_case_and_trailing_whitespace(string heading)
    {
        var spec = TaskSpec.Parse(Id, With($"## Kind\nfix\n\n{heading}\n- b-task\n"), Source);

        Assert.Equal([TaskId.Parse("b-task")], spec.DependsOn);
    }

    [Theory]
    [InlineData("## PARENT")]
    [InlineData("## Parent ")]
    [InlineData("### parent")]
    [InlineData("### PARENT ")]
    public void Parent_heading_ignores_case_and_trailing_whitespace(string heading)
    {
        var spec = TaskSpec.Parse(Id, With($"## Kind\nfix\n\n{heading}\np1\n"), Source);

        Assert.Equal(TaskId.Parse("p1"), spec.Parent);
    }

    [Theory]
    [InlineData("## kind ")]
    [InlineData("## KIND")]
    [InlineData("### kind ")]
    [InlineData("### KIND")]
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

    [Fact]
    public void Form_headings_are_read()
    {
        var markdown = IssueTitle + "### Goal\n\nMove it.\n\n### Acceptance criteria\n\n- Works\n\n### Kind\n\nfeature\n";

        var spec = TaskSpec.Parse(IssueId, markdown, Source);

        Assert.Equal(TaskKind.Feature, spec.Kind);
        Assert.Equal(markdown, spec.Body);
    }

    [Fact]
    public void No_response_means_none()
    {
        var spec = TaskSpec.Parse(
            IssueId, Issue("### Kind\nfix\n\n### Parent\n\n_No response_\n\n### Depends on\n\n_No response_"), Source);

        Assert.Null(spec.Parent);
        Assert.Empty(spec.DependsOn);
    }

    [Theory]
    [InlineData("Goal")]
    [InlineData("Acceptance criteria")]
    public void Empty_required_section_is_rejected(string name)
    {
        var goal = name == "Goal" ? TaskSpec.NoResponse : "Do it.";
        var criteria = name == "Goal" ? "- Done." : TaskSpec.NoResponse;
        var markdown = IssueTitle + $"### Goal\n\n{goal}\n\n### Acceptance criteria\n\n{criteria}\n\n### Kind\n\nfix\n";

        var ex = Assert.Throws<InvalidInputException>(() => TaskSpec.Parse(IssueId, markdown, Source));

        Assert.Contains($"the section '{name}' must not be empty", ex.Message);
    }

    [Fact]
    public void Known_section_twice_is_rejected()
    {
        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(IssueId, Issue("### Kind\nfix\n\n### Kind\nchore\n"), Source));

        Assert.Contains("the section 'Kind' appears more than once", ex.Message);
    }

    [Fact]
    public void Issue_references_resolve_to_tasks_of_the_same_project()
    {
        var spec = TaskSpec.Parse(
            IssueId, Issue("### Kind\nfix\n\n### Parent\n#3\n\n### Depends on\n- #12\n- add-spec\n"), Source);

        Assert.Equal([TaskId.Parse("claushh-issue-12"), TaskId.Parse("add-spec")], spec.DependsOn);
        Assert.Equal(TaskId.Parse("claushh-issue-3"), spec.Parent);
    }

    [Fact]
    public void Parent_may_be_a_list_line()
    {
        var spec = TaskSpec.Parse(IssueId, Issue("### Kind\nfix\n\n### Parent\n- #3\n"), Source);

        Assert.Equal(TaskId.Parse("claushh-issue-3"), spec.Parent);
    }

    [Fact]
    public void Issue_reference_in_a_file_task_is_rejected()
    {
        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(TaskId.Parse("add-x"), With("## Kind\nfix\n\n## Depends on\n- #12\n"), Source));

        Assert.Contains("each dependency must be a line '- <task id>'", ex.Message);
    }

    [Theory]
    [InlineData("- #0")]
    [InlineData("- #012")]
    [InlineData("- #")]
    [InlineData("- # 12")]
    public void Malformed_issue_reference_is_rejected(string line)
    {
        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(IssueId, Issue($"### Kind\nfix\n\n### Depends on\n{line}\n"), Source));

        Assert.Contains("each dependency must be a line '- #<number>' or '- <task id>'", ex.Message);
    }

    [Fact]
    public void Problems_lists_every_broken_rule()
    {
        var markdown = IssueTitle + "### Acceptance criteria\n\n_No response_\n\n### Kind\n\nbug\n";

        var problems = TaskSpec.Problems(IssueId, markdown);

        Assert.Equal(
        [
            "the task needs a section 'Goal' with the heading '## Goal' or '### Goal'",
            "the section 'Acceptance criteria' must not be empty",
            "the kind must be one of spec, feature, fix, chore, epic",
        ], problems);
    }

    [Fact]
    public void Problems_are_empty_for_a_valid_spec_and_listed_for_an_invalid_one()
    {
        var untitled = Valid.Replace("# Fix the login page\n", "", StringComparison.Ordinal);

        Assert.Empty(TaskSpec.Problems(Id, Valid));
        Assert.Equal(["the first line must be '# <Title>'"], TaskSpec.Problems(Id, untitled));
    }

    [Fact]
    public void Quoted_heading_is_not_a_section()
    {
        var markdown = IssueTitle + "### Goal\n> ## Kind\n> chore\n\n### Acceptance criteria\n- Done.\n\n### Kind\nfeature\n";

        var spec = TaskSpec.Parse(IssueId, markdown, Source);

        Assert.Equal(TaskKind.Feature, spec.Kind);
        Assert.Empty(TaskSpec.Problems(IssueId, markdown));
    }

    [Fact]
    public void Appended_section_ends_depends_on()
    {
        var spec = TaskSpec.Parse(
            Id, With("## Kind\nfix\n\n## Depends on\n- a-task\n## Answer from the owner (comment 1)\n> - b-task\n"), Source);

        Assert.Equal([TaskId.Parse("a-task")], spec.DependsOn);
    }

    [Fact]
    public void Missing_section_names_both_heading_forms()
    {
        var ex = Assert.Throws<InvalidInputException>(
            () => TaskSpec.Parse(Id, Valid.Replace("## Goal", "## Other", StringComparison.Ordinal), Source));

        Assert.Contains("'## Goal'", ex.Message);
        Assert.Contains("'### Goal'", ex.Message);
    }

    private static string Issue(string sections) =>
        IssueTitle + "### Goal\nDo it.\n\n### Acceptance criteria\n- Done.\n\n" + sections;

    private static string With(string sections) =>
        Valid.Replace("## Kind\nchore\n", sections, StringComparison.Ordinal);
}
