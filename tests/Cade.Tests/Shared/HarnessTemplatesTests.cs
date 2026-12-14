using Cade.Adapters.Local.Harness;
using Cade.Application.Prompts;
using Cade.Application.Sandbox;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Shared;

public sealed class HarnessTemplatesTests
{
    private static readonly string HarnessRoot = Path.Combine(RepositoryRoot.Path, "harness");

    private static readonly RepositoryId Claushh = RepositoryId.Parse("Zambrzyckii/Claushh");

    private static readonly TaskSpec Task = TaskSpec.Parse(
        TaskId.Parse("update-readme-file"), "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n", "test");

    private static GitHarness Harness => new(new HarnessLayout(HarnessRoot, new ProjectRouter(HarnessRoot)));

    private static TaskPrompt TaskPromptFor() =>
        new(Claushh, AgentBranch.For(Task.Id), Harness.ReadProjectInstructions(Claushh), Task);

    [Theory]
    [InlineData(RunKind.Implement)]
    [InlineData(RunKind.Fix)]
    [InlineData(RunKind.Review)]
    public void Every_template_renders_with_its_values(RunKind kind)
    {
        IPromptValues prompt = kind switch
        {
            RunKind.Implement => TaskPromptFor(),
            RunKind.Fix => new FixPrompt(TaskPromptFor(), "FAILURE-MARKER", "HANDOFF-MARKER"),
            _ => new ReviewPrompt(Task, Harness.ReadReviewSkill(Claushh), "DIFF-MARKER", "HANDOFF-MARKER")
        };

        var rendered = Harness.ReadPromptTemplate(kind).Render(prompt);

        Assert.Contains(Task.Body, rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", rendered, StringComparison.Ordinal);
        foreach (var marker in prompt.Values.Values.Where(value => value.EndsWith("-MARKER", StringComparison.Ordinal)))
        {
            Assert.Contains(marker, rendered, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Task_and_fix_templates_name_the_handoff_file_and_cade_check()
    {
        foreach (var kind in new[] { RunKind.Implement, RunKind.Fix })
        {
            var text = Harness.ReadPromptTemplate(kind).Text;

            Assert.Contains(SandboxLayout.HandoffFile, text, StringComparison.Ordinal);
            Assert.Contains("/harness/bin/cade-check", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Only_the_task_template_offers_the_question_file()
    {
        const string paragraph =
            "If the task leaves a choice open that only the owner can make, write the question to /handoff/question.md, " +
            "leave the workspace unchanged and stop. CADE posts the question and starts the task again with the owner's answer. " +
            "Do not ask about anything you can decide from the task, the code or the project instructions.";

        var task = Harness.ReadPromptTemplate(RunKind.Implement).Text;

        Assert.Contains(SandboxLayout.QuestionFile, task, StringComparison.Ordinal);
        Assert.Contains(paragraph, task.ReplaceLineEndings("\n").Split("\n\n").Select(block => block.Trim()));
        Assert.DoesNotContain(SandboxLayout.QuestionFile, Harness.ReadPromptTemplate(RunKind.Fix).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(SandboxLayout.QuestionFile, Harness.ReadPromptTemplate(RunKind.Review).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Review_template_offers_no_workspace()
    {
        Assert.DoesNotContain("/workspace", Harness.ReadPromptTemplate(RunKind.Review).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Claushh_instructions_no_longer_forbid_the_tests()
    {
        var text = Harness.ReadProjectInstructions(Claushh).Text;

        Assert.Contains("cade-check", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Do not run `dotnet test`", text, StringComparison.Ordinal);
    }
}
