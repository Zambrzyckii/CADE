using System.Text;
using Cade.Application.Intake;
using Cade.Application.Verification;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class FailureReportTests
{
    private const string Opening = "CADE stopped working on this task and needs you.";
    private const string Closing = "Reply /retry and a hint to start a new attempt with the hint added to the task, or close the issue to stop.";

    private static readonly RunId Run = RunId.For(TaskId.Parse("sample-issue-5"), new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));

    private static AttemptEvidence Empty() => new([], null, null, null);

    private static VerificationReport Failed(string details = "### tests\nboom", string summary = "failed: tests (exit 1)") =>
        new(null, [new RungResult("Verification", RungStatus.Failed, summary, details, [])]);

    [Fact]
    public void Reason_is_fenced()
    {
        var text = FailureReport.For("@someone broke it", Empty());

        Assert.StartsWith(Opening + "\n\n```text\n@someone broke it\n```", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_reason_is_named()
    {
        Assert.Contains("no reason was recorded", FailureReport.For(null, Empty()), StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_rungs_are_listed_with_their_details()
    {
        var report = new VerificationReport(
            null,
            [
                new RungResult("Integrity", RungStatus.Passed, "passed", null, []),
                new RungResult("Verification", RungStatus.Failed, "failed: tests (exit 1)", "### tests\nboom", []),
                new RungResult("SizeLimit", RungStatus.Failed, "too many files", "9 files changed", []),
            ]);

        var text = FailureReport.For("checks failed", new AttemptEvidence([], report, null, null));

        Assert.Contains("### Checks that failed\n", text, StringComparison.Ordinal);
        Assert.Contains("Verification, failed: tests (exit 1)\n```text\n### tests\nboom\n```", text, StringComparison.Ordinal);
        Assert.Contains("SizeLimit, too many files\n```text\n9 files changed\n```", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Integrity, passed", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Passing_report_adds_no_checks_section()
    {
        var report = new VerificationReport(null, [new RungResult("Verification", RungStatus.Passed, "passed", null, [])]);

        var text = FailureReport.For("stopped", new AttemptEvidence([], report, null, null));

        Assert.DoesNotContain("### Checks that failed", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Reviewer_reasons_are_listed_when_changes_were_requested()
    {
        var verdict = ReviewVerdict.Create(
            ReviewDecision.RequestChanges, ["Add the missing test", "Rename the helper"], MergeRecommendation.NeedsOwner, []);

        var text = FailureReport.For("review kept asking", new AttemptEvidence([], null, verdict, null));

        Assert.Contains("### Reviewer\n```text\n- Add the missing test\n- Rename the helper\n```", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Approving_verdict_adds_no_reviewer_section()
    {
        var verdict = ReviewVerdict.Create(ReviewDecision.Approve, [], MergeRecommendation.MergeAsIs, []);

        var text = FailureReport.For("stopped", new AttemptEvidence([], null, verdict, null));

        Assert.DoesNotContain("### Reviewer", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Runs_are_listed_in_inline_code()
    {
        var second = RunId.For(TaskId.Parse("sample-issue-5"), new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero), RunKind.Fix, 1);

        var text = FailureReport.For("stopped", new AttemptEvidence([Run, second], null, null, null));

        Assert.Contains($"Runs of this attempt\n- `{Run.Value}`\n- `{second.Value}`", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_without_runs_still_names_the_reason()
    {
        var text = FailureReport.For("dependency sample-issue-3 was closed without merge", Empty());

        Assert.Equal(
            $"{Opening}\n\n```text\ndependency sample-issue-3 was closed without merge\n```\n\n{Closing}",
            text);
    }

    [Fact]
    public void Report_ends_with_the_retry_line()
    {
        Assert.EndsWith("\n\n" + Closing, FailureReport.For("stopped", new AttemptEvidence([Run], Failed(), null, null)), StringComparison.Ordinal);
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

        var text = FailureReport.For(huge, new AttemptEvidence([Run], report, null, null));

        Assert.True(Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes);
        Assert.Contains("[cut at ", text, StringComparison.Ordinal);
        Assert.EndsWith(Closing, text, StringComparison.Ordinal);
    }

    [Fact]
    public void One_long_detail_is_cut_to_the_detail_limit()
    {
        var huge = string.Join('\n', Enumerable.Repeat(new string('x', 200), 400));

        var text = FailureReport.For("stopped", new AttemptEvidence([], Failed(huge), null, null));

        var detail = text.Split("```text\n")[2].Split("\n```")[0];
        Assert.True(Encoding.UTF8.GetByteCount(detail) <= FailureReport.MaxDetailBytes);
        Assert.EndsWith($"[cut at {FailureReport.MaxDetailBytes} bytes]", detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Purpose_follows_the_state_since_in_unix_seconds()
    {
        var since = new DateTimeOffset(2026, 12, 14, 10, 0, 0, 900, TimeSpan.FromHours(1));

        Assert.Equal($"failure-report-{since.ToUnixTimeSeconds()}", FailureReport.PurposeFor(since));
        Assert.True(TaskId.TryParse(FailureReport.PurposeFor(since), out _));
    }
}
