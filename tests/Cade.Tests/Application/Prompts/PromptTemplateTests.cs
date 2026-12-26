using Cade.Application.Prompts;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Prompts;

public sealed class PromptTemplateTests
{
    private const string AllPlaceholders = "{{repo}} on {{branch}}\n{{project_instructions}}\n{{size_limit}}\n{{task}}";

    private static readonly string SizeLimit = SizeLimitText.For(SampleRun.Verification());

    private static readonly TaskId Id = TaskId.Parse("fix-login-page");

    private static TaskSpec SpecWith(string taskBody) =>
        new(Id, TaskTitle.Parse("Fix the login page"), taskBody, TaskKind.Chore, null, []);

    private static TaskPrompt PromptFor(
        string taskBody = "# Fix the login page\n\n## Goal\nDo it.\n\n## Acceptance criteria\n- Done.\n") =>
        new(
            RepositoryId.Parse("a/b"), AgentBranch.Parse("agent/t1"), new ProjectInstructions("Be careful."),
            SampleRun.Verification(), SpecWith(taskBody));

    [Fact]
    public void Renders_all_placeholders()
    {
        var result = new PromptTemplate(AllPlaceholders).Render(PromptFor("the task body"));

        Assert.Equal($"a/b on agent/t1\nBe careful.\n{SizeLimit}\nthe task body", result);
    }

    [Fact]
    public void Values_are_not_expanded_again()
    {
        var result = new PromptTemplate(AllPlaceholders).Render(PromptFor("Show {{repo}} in the header"));

        Assert.Equal($"a/b on agent/t1\nBe careful.\n{SizeLimit}\nShow {{{{repo}}}} in the header", result);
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
            () => new PromptTemplate("{{repo}} {{branch}} {{project_instructions}} {{size_limit}}").Render(PromptFor()));

        Assert.Equal("No placeholder in the template for the values: task.", error.Message);
    }

    [Fact]
    public void Fix_prompt_fills_failure_and_handoff()
    {
        var prompt = new FixPrompt(PromptFor("the task body"), "backend-tests failed", "I changed the readme.");

        var result = new PromptTemplate(AllPlaceholders + "\n{{failure}}\n{{handoff}}").Render(prompt);

        Assert.Equal(
            $"a/b on agent/t1\nBe careful.\n{SizeLimit}\nthe task body\nbackend-tests failed\nI changed the readme.", result);
    }

    [Fact]
    public void Fix_prompt_without_a_handoff_says_so()
    {
        var prompt = new FixPrompt(PromptFor("the task body"), "backend-tests failed", null);

        var result = new PromptTemplate(AllPlaceholders + "\n{{failure}}\n{{handoff}}").Render(prompt);

        Assert.EndsWith(EarlierHandoff.None, result, StringComparison.Ordinal);
    }

    [Fact]
    public void Review_prompt_fills_its_five_values()
    {
        var prompt = new ReviewPrompt(
            Spec: SpecWith("the task body"),
            ReviewSkill: "Check the criteria.",
            Rules: SampleRun.Verification(),
            Diff: "+added line",
            Handoff: "I changed the readme.");

        var result = new PromptTemplate("{{review_skill}}|{{size_limit}}|{{task}}|{{handoff}}|{{diff}}").Render(prompt);

        Assert.Equal($"Check the criteria.|{SizeLimit}|the task body|I changed the readme.|+added line", result);
    }

    [Fact]
    public void Review_prompt_without_a_handoff_says_so()
    {
        var prompt = new ReviewPrompt(
            Spec: SpecWith("the task body"),
            ReviewSkill: "Check the criteria.",
            Rules: SampleRun.Verification(),
            Diff: "+added line",
            Handoff: null);

        var result = new PromptTemplate("{{review_skill}}|{{size_limit}}|{{task}}|{{handoff}}|{{diff}}").Render(prompt);

        Assert.Equal($"Check the criteria.|{SizeLimit}|the task body|{EarlierHandoff.None}|+added line", result);
    }
}
