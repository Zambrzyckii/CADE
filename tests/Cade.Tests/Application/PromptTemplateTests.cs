using Cade.Application.Prompts;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class PromptTemplateTests
{
    private const string AllPlaceholders = "{{repo}} on {{branch}}\n{{project_instructions}}\n{{task}}";

    private static readonly TaskId Id = TaskId.Parse("fix-login-page");

    private static TaskPrompt PromptFor(string taskBody = "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n") =>
        new(
            RepositoryId.Parse("a/b"),
            AgentBranch.Parse("agent/t1"),
            new ProjectInstructions("Be careful."),
            new TaskSpec(Id, TaskTitle.Parse("Fix the login page"), taskBody, TaskKind.Chore, null, []));

    [Fact]
    public void Renders_all_placeholders()
    {
        var result = new PromptTemplate(AllPlaceholders).Render(PromptFor("the task body"));

        Assert.Equal("a/b on agent/t1\nBe careful.\nthe task body", result);
    }

    [Fact]
    public void Values_are_not_expanded_again()
    {
        var result = new PromptTemplate(AllPlaceholders).Render(PromptFor("Show {{repo}} in the header"));

        Assert.Equal("a/b on agent/t1\nBe careful.\nShow {{repo}} in the header", result);
    }

    [Fact]
    public void Placeholder_without_value_throws()
    {
        var error = Assert.Throws<InvalidInputException>(
            () => new PromptTemplate(AllPlaceholders + " {{owner}}").Render(PromptFor()));

        Assert.Equal("The template has the placeholder 'owner' but no value was given.", error.Message);
    }

    [Fact]
    public void Value_without_placeholder_throws()
    {
        var error = Assert.Throws<InvalidInputException>(
            () => new PromptTemplate("{{repo}} {{branch}} {{project_instructions}}").Render(PromptFor()));

        Assert.Equal("No placeholder in the template for the values: task.", error.Message);
    }
}
