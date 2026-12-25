using System.Text;
using Cade.Application.Prompts;
using Cade.Application.Tasks;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Diff;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Tasks;

public sealed class FixBriefsTests
{
    private const string Marker = "[brief truncated]";

    [Fact]
    public void Brief_lists_every_failed_rung_in_order()
    {
        var report = new VerificationReport(
            null,
            [
                new RungResult(
                    "Verification",
                    RungStatus.Failed,
                    "failed: ok (exit 1), lint (exit 2)",
                    "### ok\nerror CS0103\n\n### lint\n",
                    []),
                new RungResult("Integrity", RungStatus.Recorded, "rules fired: x", null, ["x"]),
                new RungResult("Size limit", RungStatus.Failed, "over the limit: 7 files", "Make a smaller change.", []),
                new RungResult(
                    "Specification gate", RungStatus.Failed, "a chore may not change x", "a chore may not change x", []),
                new RungResult("Architecture", RungStatus.Passed, "passed: layers", null, []),
            ]);

        var brief = FixBriefs.For(report);

        Assert.Equal(
            "## Verification\n\nfailed: ok (exit 1), lint (exit 2)\n\n### ok\nerror CS0103\n\n### lint\n\n\n"
            + "## Size limit\n\nover the limit: 7 files\n\nMake a smaller change.\n\n"
            + "## Specification gate\n\na chore may not change x",
            brief);
    }

    [Fact]
    public void Brief_lists_every_reason_of_the_reviewer()
    {
        var verdict = ReviewVerdict.Create(
            ReviewApproval.RequestChanges, ["Add the missing test for the empty list", "Rename Foo"],
            MergeRecommendation.NeedsOwner, []);

        var brief = FixBriefs.For(verdict);

        Assert.Equal(
            "## Review\n\nThe reviewer asked for these changes.\n\n- Add the missing test for the empty list\n- Rename Foo",
            brief);
    }

    [Fact]
    public void Owner_request_is_quoted()
    {
        var brief = FixBriefs.ForOwnerRequest("Rename the helper.\r\n\r\nKeep the tests.\n");

        Assert.Equal(
            "## Owner request\n\nThe owner reviewed the open pull request and asked for these changes. "
            + "Do what the request asks.\n\n> Rename the helper.\n>\n> Keep the tests.",
            brief);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public void Empty_owner_request_asks_to_finish_the_task(string request)
    {
        Assert.Equal(
            "## Owner request\n\nThe owner asked for a new attempt on the open pull request. Finish the task from the branch as it is.",
            FixBriefs.ForOwnerRequest(request));
    }

    [Fact]
    public void Owner_request_is_cut_at_the_limit()
    {
        var brief = FixBriefs.ForOwnerRequest(string.Join('\n', Enumerable.Repeat(new string('r', 99), 1000)));

        Assert.EndsWith("\n" + Marker, brief);
        Assert.True(Encoding.UTF8.GetByteCount(brief[..^(Marker.Length + 1)]) <= FixBriefs.MaxBytes);
    }

    [Fact]
    public void Brief_is_cut_at_its_limit()
    {
        var lines = Enumerable.Range(0, 5000).Select(i => $"error line {i}");
        var report = new VerificationReport(
            null, [new RungResult("Verification", RungStatus.Failed, "failed: ok (exit 1)", string.Join('\n', lines), [])]);
        var reasons = Enumerable.Range(0, ReviewVerdict.MaxItems)
            .Select(i => new string((char)('a' + (i % 26)), ReviewVerdict.MaxTextLength));
        var verdict = ReviewVerdict.Create(ReviewApproval.RequestChanges, [.. reasons], MergeRecommendation.NeedsOwner, []);

        var briefs = new[] { FixBriefs.For(report), FixBriefs.For(verdict) };

        foreach (var brief in briefs)
        {
            Assert.EndsWith("\n" + Marker, brief);
            Assert.True(Encoding.UTF8.GetByteCount(brief[..^(Marker.Length + 1)]) <= FixBriefs.MaxBytes);
        }

        Assert.StartsWith("## Verification\n\nfailed: ok (exit 1)\n\nerror line 0\n", briefs[0]);
        Assert.DoesNotContain("error line 4999", briefs[0]);
    }

    [Fact]
    public void Largest_prompts_fit_the_argument_limit()
    {
        var diff = ReviewDiff.Prepare(
            new ChangeSet(
            [
                new FileChange(
                    Path: "a.cs", Kind: ChangeKind.Modified, Rename: null, IsBinary: false, AddedLines: [], RemovedLines: [],
                    Patch: WholeFile("diff", ReviewDiff.MaxBytes * 2)),
            ]),
            []).Text;
        var handoff = new string('h', 32 * 1024) + "\n[handoff truncated at 32 KiB]";
        var body = "# Update the readme file\n\n## Goal\n" + new string('g', 4096 - 70)
            + "\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n";
        var task = TaskSpec.Parse(TaskId.Parse("largest-task"), body, "largest");
        var harness = Path.Combine(RepositoryRoot.Path, "harness");
        var skill = File.ReadAllText(Path.Combine(harness, "projects", "claushh", "review-skill.md"));
        var instructions = new ProjectInstructions(File.ReadAllText(Path.Combine(harness, "projects", "claushh", "CLAUDE.md")));
        var review = new PromptTemplate(File.ReadAllText(Path.Combine(harness, "prompts", "review.md")));
        var fix = new PromptTemplate(File.ReadAllText(Path.Combine(harness, "prompts", "fix.md")));
        var brief = FixBriefs.For(new VerificationReport(
            null,
            [new RungResult(
                "Verification", RungStatus.Failed, "failed: ok (exit 1)", WholeFile("brief", FixBriefs.MaxBytes * 2), [])]));

        var reviewPrompt = review.Render(new ReviewPrompt(
            Spec: task, ReviewSkill: skill, Rules: SampleRun.Verification(), Diff: diff, Handoff: handoff));
        var fixPrompt = fix.Render(new FixPrompt(
            new TaskPrompt(
                RepositoryId.Parse("acme/widgets"), AgentBranch.Parse("agent/largest"), instructions,
                SampleRun.Verification(), task),
            brief, handoff));

        Assert.True(Encoding.UTF8.GetByteCount(reviewPrompt) < PromptTemplate.MaxPromptBytes);
        Assert.True(Encoding.UTF8.GetByteCount(fixPrompt) < PromptTemplate.MaxPromptBytes);
    }

    private static string WholeFile(string name, int bytes)
    {
        var line = name + new string('x', 70);
        return string.Join('\n', Enumerable.Repeat(line, bytes / 40));
    }
}
