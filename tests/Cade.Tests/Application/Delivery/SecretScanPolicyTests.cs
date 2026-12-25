using Cade.Application.Delivery;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Domain.Secrets;
using static Cade.Tests.Support.Verification.LadderSamples;

namespace Cade.Tests.Application.Delivery;

public sealed class SecretScanPolicyTests
{
    [Fact]
    public void Every_registered_secret_and_the_sk_ant_prefix_are_needles()
    {
        var secrets = new SecretSet(
        [
            new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), "test-claude-token"),
            new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), "test-github-token"),
        ]);

        var needles = SecretScanPolicy.NeedlesFor(secrets);

        Assert.Equal(["CLAUDE_CODE_OAUTH_TOKEN", "CADE_GITHUB_TOKEN", "Anthropic key prefix"], needles.Select(n => n.Label));
        Assert.Equal(["test-claude-token", "test-github-token", "sk-ant-"], needles.Select(n => n.Text));
    }

    private static readonly SecretSet Secrets = new(
    [
        new Secret(SecretKey.Parse("CLAUDE_CODE_OAUTH_TOKEN"), "test-claude-token"),
        new Secret(SecretKey.Parse("CADE_GITHUB_TOKEN"), "test-github-token"),
    ]);

    [Fact]
    public void No_label_contains_a_needle()
    {
        var needles = SecretScanPolicy.NeedlesFor(Secrets);

        Assert.All(
            needles,
            label => Assert.All(needles, needle => Assert.DoesNotContain(needle.Text, label.Label, StringComparison.Ordinal)));
    }

    [Fact]
    public void Withheld_hold_comment_of_every_refusal_reason_passes_the_comment_check()
    {
        var marker = "x <!-- cade key=a -->";
        var bodies = new[]
        {
            "has sk-ant-abc", "has test-claude-token", "has test-github-token", marker, new string('a', CommentText.MaxBytes + 1),
        };

        foreach (var body in bodies)
        {
            var refusal = CommentChecks.Check(body, Secrets);

            Assert.NotNull(refusal);
            Assert.Null(CommentChecks.Check(WorkflowHoldComment.Withheld(refusal.Reason), Secrets));
        }
    }
}
