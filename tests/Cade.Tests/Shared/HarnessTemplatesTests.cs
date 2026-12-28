using Cade.Adapters.Local.Harness;
using Cade.Application.Night.Triage;
using Cade.Application.Prompts;
using Cade.Application.Runs.Kinds.Plan;
using Cade.Application.Runs.Kinds.Sweep;
using Cade.Application.Runs.Kinds.Triage;
using Cade.Application.Sandbox.Mounts;
using Cade.Domain.Findings;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Cade.Domain.Runs.AgentDocuments;
using Cade.Domain.Tasks;

namespace Cade.Tests.Shared;

public sealed class HarnessTemplatesTests
{
    private static readonly string HarnessRoot = Path.Combine(RepositoryRoot.Path, "harness");

    private static readonly RepositoryId Claushh = RepositoryId.Parse("Zambrzyckii/Claushh");

    private static readonly TaskSpec Task = TaskSpec.Parse(
        TaskId.Parse("update-readme-file"),
        "# Update the readme file\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n", "test");

    private static GitHarness Harness => new(new HarnessLayout(HarnessRoot, new ProjectRouter(HarnessRoot)));

    private static TaskPrompt TaskPromptFor() =>
        new(Claushh, AgentBranch.For(Task.Id), Harness.ReadProjectInstructions(Claushh), Harness.ReadVerification(Claushh), Task);

    private static FindingSummary Finding(long key) =>
        new(new FindingKey(key), FindingSource.Sweep, "The readme is wrong.", "README.md", null, null, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData(PromptKind.Implement)]
    [InlineData(PromptKind.Fix)]
    [InlineData(PromptKind.Review)]
    [InlineData(PromptKind.Plan)]
    [InlineData(PromptKind.Sweep)]
    [InlineData(PromptKind.Triage)]
    public void Every_template_renders_with_its_values(PromptKind kind)
    {
        IPromptValues prompt = kind switch
        {
            PromptKind.Implement => TaskPromptFor(),
            PromptKind.Fix => new FixPrompt(Prompt: TaskPromptFor(), Failure: "FAILURE-MARKER", Handoff: "HANDOFF-MARKER"),
            PromptKind.Plan => new PlanPrompt(
                Repository: Claushh,
                Instructions: Harness.ReadProjectInstructions(Claushh),
                PlanSkill: Harness.ReadSkill(Claushh, RunKind.Plan),
                Rules: Harness.ReadVerification(Claushh),
                Spec: Task,
                Feedback: "FEEDBACK-MARKER"),
            PromptKind.Sweep => new SweepPrompt(
                Repository: Claushh,
                Instructions: Harness.ReadProjectInstructions(Claushh),
                SweepSkill: Harness.ReadSkill(Claushh, RunKind.Sweep),
                Night: new DateOnly(2026, 12, 21)),
            PromptKind.Triage => new TriagePrompt(
                Repository: Claushh,
                Instructions: Harness.ReadProjectInstructions(Claushh),
                Rules: Harness.ReadVerification(Claushh),
                Night: new DateOnly(2026, 12, 21),
                Triage: TriageInput.For(
                    untriaged: [Finding(7)],
                    untriagedCount: 1,
                    judged: [new JudgedFinding(Finding(3), FindingVerdict.Reject, "It is no problem.")],
                    openIssues: [new IssueSnapshot(5, "An issue", "", IssueState.Open, new HostUser(1, "owner"), [], false)])),
            _ => new ReviewPrompt(
                Spec: Task,
                ReviewSkill: Harness.ReadSkill(Claushh, RunKind.Review),
                Rules: Harness.ReadVerification(Claushh),
                Diff: "DIFF-MARKER",
                Handoff: "HANDOFF-MARKER")
        };

        var rendered = Harness.ReadPromptTemplate(kind).Render(prompt);

        Assert.Equal(
            kind is not (PromptKind.Sweep or PromptKind.Triage), rendered.Contains(Task.Body, StringComparison.Ordinal));
        Assert.DoesNotContain("{{", rendered, StringComparison.Ordinal);
        foreach (var marker in prompt.Values.Values.Where(value => value.EndsWith("-MARKER", StringComparison.Ordinal)))
        {
            Assert.Contains(marker, rendered, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Task_and_fix_templates_name_the_handoff_file_and_cade_check()
    {
        foreach (var kind in new[] { PromptKind.Implement, PromptKind.Fix })
        {
            var text = Harness.ReadPromptTemplate(kind).Text;

            Assert.Contains(SandboxLayout.HandoffFile, text, StringComparison.Ordinal);
            Assert.Contains("/harness/bin/cade-check", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Continue_template_renders_with_its_values()
    {
        var prompt = new ContinuePrompt(TaskPromptFor(), "REQUEST-MARKER");

        var rendered = Harness.ReadPromptTemplate(PromptKind.Continue).Render(prompt);

        Assert.Contains(Task.Body, rendered, StringComparison.Ordinal);
        Assert.Contains("REQUEST-MARKER", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Continue_template_names_the_handoff_file_and_cade_check_and_does_not_say_a_check_failed()
    {
        var text = Harness.ReadPromptTemplate(PromptKind.Continue).Text;

        Assert.Contains(SandboxLayout.HandoffFile, text, StringComparison.Ordinal);
        Assert.Contains("/harness/bin/cade-check", text, StringComparison.Ordinal);
        Assert.DoesNotContain("failed the checks", text, StringComparison.Ordinal);
        Assert.DoesNotContain("do not widen", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Task_template_and_a_rendered_continuation_offer_the_same_question_paragraph()
    {
        var task = Harness.ReadPromptTemplate(PromptKind.Implement).Text;
        var continuation = Harness.ReadPromptTemplate(PromptKind.Continue)
            .Render(new ContinuePrompt(TaskPromptFor(), "REQUEST-MARKER"));

        Assert.Contains(SandboxLayout.QuestionFile, QuestionOffer.Paragraph, StringComparison.Ordinal);
        foreach (var text in new[] { task, continuation })
        {
            Assert.Contains(QuestionOffer.Paragraph, text.ReplaceLineEndings("\n").Split("\n\n").Select(block => block.Trim()));
        }
    }

    [Fact]
    public void Fix_and_review_templates_never_offer_the_question_file()
    {
        Assert.DoesNotContain(
            SandboxLayout.QuestionFile, Harness.ReadPromptTemplate(PromptKind.Fix).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(
            SandboxLayout.QuestionFile, Harness.ReadPromptTemplate(PromptKind.Review).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Writer_templates_offer_the_document_with_its_limits()
    {
        var textLimit = $"{AgentDocumentLimits.MaxTextBytes / 1024} KiB";
        var pictureCount = $"{AgentDocumentLimits.MaxPictures} pictures";
        var pictureLimit = $"{AgentDocumentLimits.MaxPictureBytes / (1024 * 1024)} MiB";

        foreach (var kind in new[] { PromptKind.Implement, PromptKind.Fix, PromptKind.Continue })
        {
            var text = Harness.ReadPromptTemplate(kind).Text;

            Assert.Contains(SandboxLayout.DocumentFile, text, StringComparison.Ordinal);
            Assert.Contains($"{SandboxLayout.PicturesPath}/", text, StringComparison.Ordinal);
            Assert.Contains(textLimit, text, StringComparison.Ordinal);
            Assert.Contains(pictureCount, text, StringComparison.Ordinal);
            Assert.Contains(pictureLimit, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Other_templates_never_name_the_document()
    {
        foreach (var kind in new[] { PromptKind.Review, PromptKind.Plan, PromptKind.Sweep, PromptKind.Triage })
        {
            Assert.DoesNotContain(
                SandboxLayout.DocumentFile, Harness.ReadPromptTemplate(kind).Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Review_template_offers_no_workspace()
    {
        Assert.DoesNotContain("/workspace", Harness.ReadPromptTemplate(PromptKind.Review).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Claushh_instructions_name_the_checks()
    {
        var text = Harness.ReadProjectInstructions(Claushh).Text;

        foreach (var expected in new[] { "backend-build", "backend-tests", "web-tests", "web-build", "CLAUSHH_TEST_DATABASE" })
        {
            Assert.Contains(expected, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Do not run `dotnet test`", text, StringComparison.Ordinal);
    }
}
