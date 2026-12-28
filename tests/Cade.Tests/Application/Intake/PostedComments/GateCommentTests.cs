using System.Text;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Policy;
using Cade.Application.Verification.Changes;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;
using static Cade.Tests.Support.Verification.LadderSamples;

namespace Cade.Tests.Application.Intake.PostedComments;

public sealed class GateCommentTests
{
    private static readonly MergeProposal AsIs =
        new("code", MergeRecommendation.MergeAsIs, RunId.For(TaskId.Parse("t1"), DateTimeOffset.UnixEpoch, RunRole.Review, 1));

    private static GateResult Gate(string category, params FiredRule[] fired) => new(category, fired, []);

    private static string[] LinesOutsideFences(string body)
    {
        var outside = new List<string>();
        var inside = false;
        foreach (var line in body.Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                inside = !inside;
                continue;
            }

            if (!inside)
            {
                outside.Add(line);
            }
        }

        return [.. outside];
    }

    [Fact]
    public void Gate_comment_fences_the_paths()
    {
        const string path = "docs/@someone ![x](https://e.invalid/a).md";
        var gate = Gate(
            NeverAloneCategory.DeletedFilesOrPublicApi,
            new FiredRule(NeverAloneCategory.DeletedFilesOrPublicApi, $"files deleted: {path}"));

        var body = GateComment.For(gate, AsIs);

        Assert.Contains($"```text\n{NeverAloneCategory.DeletedFilesOrPublicApi}, files deleted: {path}\n```", body);
        Assert.DoesNotContain(path, string.Join('\n', LinesOutsideFences(body)));
        Assert.StartsWith($"CADE put this pull request in the category {NeverAloneCategory.DeletedFilesOrPublicApi}.", body);
        Assert.Contains("These rules need the owner's decision.", body);
    }

    [Fact]
    public void Gate_comment_fence_is_longer_than_a_backtick_run_in_a_path()
    {
        var gate = Gate(
            NeverAloneCategory.Harness, new FiredRule(NeverAloneCategory.Harness, "paths match CLAUDE.md: a````b.md"));

        var body = GateComment.For(gate, null);

        Assert.Contains("`````text\n", body);
    }

    [Fact]
    public void Routine_comment_names_no_rule()
    {
        var body = GateComment.For(Gate("docs"), null);

        Assert.Equal(
            "CADE put this pull request in the category docs.\n\nNo rule of the policy gate fired.\n\n"
            + "CADE does not merge by itself at level Ask. Merge or close the pull request, on GitHub or in the panel, "
            + "or reply /fix and the change you want.",
            body);
        Assert.DoesNotContain("```", body);
    }

    [Fact]
    public void Proposal_is_named()
    {
        var asIs = GateComment.For(Gate("code"), AsIs);
        var review = GateComment.For(Gate("code"), AsIs with { Recommendation = MergeRecommendation.NeedsOwner });

        Assert.Contains("The reviewer proposes to merge it as is.", asIs);
        Assert.Contains("The reviewer proposes that the owner reviews it before merging.", review);
        Assert.DoesNotContain("proposes", GateComment.For(Gate("code"), null));
        Assert.EndsWith(
            "CADE does not merge by itself at level Ask. Merge or close the pull request, on GitHub or in the panel, "
            + "or reply /fix and the change you want.",
            asIs);
    }

    [Fact]
    public void Gate_comment_stays_within_the_limit()
    {
        var detail = "paths match x: " + string.Concat(Enumerable.Repeat("a`b`", 40_000));
        var body = GateComment.For(Gate(NeverAloneCategory.Harness, new FiredRule(NeverAloneCategory.Harness, detail)), AsIs);

        Assert.True(Encoding.UTF8.GetByteCount(body) <= CommentText.MaxBytes);
        Assert.EndsWith("reply /fix and the change you want.", body);
    }

    [Fact]
    public void Gate_comment_at_the_limit_fits()
    {
        string Comment(string detail) => GateComment.For(
            Gate(NeverAloneCategory.Harness, new FiredRule(Category: NeverAloneCategory.Harness, Detail: detail)), AsIs);
        var room = CommentText.MaxBytes - (Encoding.UTF8.GetByteCount(Comment("x")) - 1);

        var fits = Comment(new string('a', room));
        var over = Comment(new string('a', room + 1));

        Assert.Equal(CommentText.MaxBytes, Encoding.UTF8.GetByteCount(fits));
        Assert.Contains(new string('a', room), fits);
        Assert.True(Encoding.UTF8.GetByteCount(over) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", over);
        Assert.EndsWith("reply /fix and the change you want.", over);
    }

    [Fact]
    public void Workflow_hold_comment_fences_the_patch()
    {
        var patch =
            "diff --git a/.github/workflows/ci.yml b/.github/workflows/ci.yml\n+++ b/.github/workflows/ci.yml\n+name: ci\n";
        var held = new[] { Change(".github/workflows/ci.yml", ChangeKind.Added) with { Patch = patch } };

        var body = WorkflowHoldComment.For(held);

        Assert.StartsWith(
            "CADE held this change back, because it changes GitHub Actions workflows, which CADE never pushes.", body);
        Assert.Contains("<details>\n<summary>Patch of the workflow files</summary>", body);
        Assert.Contains($"```diff\n{patch.TrimEnd('\n')}\n```", body);
        Assert.EndsWith("Close this issue to drop the task. To make the change, commit it yourself.", body);
        Assert.DoesNotContain(".github/workflows/ci.yml", string.Join('\n', LinesOutsideFences(body)));
    }

    [Fact]
    public void Long_patch_is_cut_within_the_limit()
    {
        var patch = string.Join('\n', Enumerable.Range(0, 20_000).Select(line => $"+line {line} with ``` backticks"));
        var held = new[] { Change(".github/workflows/ci.yml", ChangeKind.Added) with { Patch = patch } };

        var body = WorkflowHoldComment.For(held);

        Assert.True(Encoding.UTF8.GetByteCount(body) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", body);
        Assert.EndsWith("Close this issue to drop the task. To make the change, commit it yourself.", body);
    }

    [Fact]
    public void Workflow_hold_comment_at_the_limit_fits()
    {
        string Comment(string patch) =>
            WorkflowHoldComment.For([Change(".github/workflows/ci.yml", ChangeKind.Added) with { Patch = patch }]);
        var room = CommentText.MaxBytes - (Encoding.UTF8.GetByteCount(Comment("x")) - 1);

        var fits = Comment(new string('+', room));
        var over = Comment(new string('+', room + 1));

        Assert.Equal(CommentText.MaxBytes, Encoding.UTF8.GetByteCount(fits));
        Assert.Contains(new string('+', room), fits);
        Assert.True(Encoding.UTF8.GetByteCount(over) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", over);
        Assert.EndsWith("Close this issue to drop the task. To make the change, commit it yourself.", over);
    }
}
