using System.Text;
using Cade.Application.Intake.Failures;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Intake.PostedComments;

public sealed class FailureCommentTests
{
    private const string Opening = "CADE stopped working on this task and needs you.";
    private const string Closing =
        "Reply /retry and a hint to start a new attempt with the hint added to the task, or close the issue to stop.";

    private static readonly RunId Run = RunId.For(
        TaskId.Parse("sample-issue-5"), new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));

    private static AttemptEvidence Empty() => new([], null, null, null);

    private static VerificationReport Failed(string details = "### tests\nboom", string summary = "failed: tests (exit 1)") =>
        new(null, [new RungResult("Verification", RungStatus.Failed, summary, details, [])]);

    [Fact]
    public void Reason_is_fenced()
    {
        var text = FailureComment.For("@someone broke it", Empty(), null);

        Assert.StartsWith(Opening + "\n\n```text\n@someone broke it\n```", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_with_a_fence_of_its_own_stays_inside_one()
    {
        var report = new VerificationReport(
            null, [new RungResult("Specification", RungStatus.Failed, "a ```` b @user", "details", [])]);

        var text = FailureComment.For("stopped", new AttemptEvidence([], report, null, null), null);

        Assert.Contains("Specification\n`````text\na ```` b @user\ndetails\n`````", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Reviewer_reasons_are_listed_when_changes_were_requested()
    {
        var verdict = ReviewVerdict.Create(
            ReviewApproval.RequestChanges, ["Add the missing test", "Rename the helper"], MergeRecommendation.NeedsOwner, []);

        var text = FailureComment.For("review kept asking", new AttemptEvidence([], null, verdict, null), null);

        Assert.Contains(
            "### Reviewer\n```text\n- Add the missing test\n- Rename the helper\n```", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Long_details_are_cut()
    {
        var huge = string.Join('\n', Enumerable.Repeat(new string('x', 200), 400));
        var report = new VerificationReport(
            null,
            [
                new RungResult("Verification", RungStatus.Failed, "failed one", huge, []),
                new RungResult("Architecture", RungStatus.Failed, "failed two", huge, []),
                new RungResult("SizeLimit", RungStatus.Failed, "failed three", huge, []),
                new RungResult("Integrity", RungStatus.Failed, "failed four", huge, []),
                new RungResult("Specification", RungStatus.Failed, "failed five", huge, []),
                new RungResult("Extra", RungStatus.Failed, "failed six", huge, []),
                new RungResult("Other", RungStatus.Failed, "failed seven", huge, []),
                new RungResult("Last", RungStatus.Failed, "failed eight", huge, []),
            ]);

        var text = FailureComment.For(huge, new AttemptEvidence([Run], report, null, null), null);

        Assert.True(Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", text, StringComparison.Ordinal);
        Assert.EndsWith(Closing, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Closing_line_survives_evidence_that_cannot_fit()
    {
        var rungs = Enumerable.Range(0, 3000)
            .Select(i => new RungResult("Verification", RungStatus.Failed, $"failed {i}", "x", [])).ToList();
        var runs = Enumerable.Range(0, 3000).Select(i => RunId.Parse($"sample-issue-5-20261214{i:000000}")).ToList();
        var huge = new string('x', 100_000);

        var text = FailureComment.For(huge, new AttemptEvidence(runs, new VerificationReport(null, rungs), null, null), null);

        Assert.True(Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes);
        Assert.StartsWith(Opening, text, StringComparison.Ordinal);
        Assert.EndsWith("\n\n" + Closing, text, StringComparison.Ordinal);
    }

    [Fact]
    public void One_long_detail_is_cut_to_the_detail_limit()
    {
        var huge = string.Join('\n', Enumerable.Repeat(new string('x', 200), 400));

        var text = FailureComment.For("stopped", new AttemptEvidence([], Failed(huge), null, null), null);

        var detail = text.Split("```text\n")[2].Split("\n```")[0];
        Assert.True(Encoding.UTF8.GetByteCount(detail) <= FailureComment.MaxDetailBytes);
        Assert.EndsWith($"[cut at {FailureComment.MaxDetailBytes} bytes]", detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Failure_comment_at_the_limit_fits()
    {
        var rungs = Enumerable.Range(0, 7).Select(i => new RungResult(
            Rung: $"Rung{i}", Status: RungStatus.Failed, Summary: "failed", Details: new string('x', 8_000), Fired: [])).ToList();
        string Comment(string reason) =>
            FailureComment.For(reason, new AttemptEvidence([], new VerificationReport(null, rungs), null, null), null);
        var room = CommentText.MaxBytes - (Encoding.UTF8.GetByteCount(Comment("r")) - 1);

        var fits = Comment(new string('r', room));
        var over = Comment(new string('r', room + 1));

        Assert.Equal(CommentText.MaxBytes, Encoding.UTF8.GetByteCount(fits));
        Assert.DoesNotContain("[cut at ", fits, StringComparison.Ordinal);
        Assert.True(Encoding.UTF8.GetByteCount(over) <= CommentText.MaxBytes);
        Assert.Contains($"[cut at {FailureComment.MaxDetailBytes / 2} bytes]", over, StringComparison.Ordinal);
        Assert.EndsWith("\n\n" + Closing, over, StringComparison.Ordinal);
    }

    [Fact]
    public void Purpose_follows_the_state_since_in_unix_seconds()
    {
        var since = new DateTimeOffset(2026, 12, 14, 10, 0, 0, 900, TimeSpan.FromHours(1));

        Assert.Equal($"failure-report-{since.ToUnixTimeSeconds()}", FailureComment.PurposeFor(since).Value);
        Assert.True(TaskId.TryParse(FailureComment.PurposeFor(since).Value, out _, out _));
    }
}
