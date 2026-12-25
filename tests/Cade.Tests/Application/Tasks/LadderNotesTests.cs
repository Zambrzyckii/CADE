using Cade.Application.Delivery.PullRequests;
using Cade.Application.Queue;
using Cade.Application.Queue.Leases;
using Cade.Application.Runs;
using Cade.Application.Tasks;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Tasks;

public sealed class LadderNotesTests
{
    [Fact]
    public void Notes_follow_the_rungs_then_review_then_fix_rounds()
    {
        var attempt = AttemptWith(
            new VerificationReport(
                null,
                [
                    new RungResult("Verification", RungStatus.Passed, "passed: ok", null, []),
                    new RungResult(
                        "Size limit", RungStatus.Passed, "1 production files and 4 lines, 0 test files and 0 lines", null, []),
                ]),
            Verdict(MergeRecommendation.MergeAsIs, []));

        var notes = LadderNotes.For(attempt);

        Assert.Equal(
            [
                ("Verification", "passed: ok"),
                ("Size limit", "1 production files and 4 lines, 0 test files and 0 lines"),
                ("Review", "approved, merge as is"),
                ("Fix rounds", "0"),
            ],
            notes.Select(note => (note.Stage, note.Result)));
    }

    [Fact]
    public void Findings_are_counted_in_the_review_note()
    {
        var findings = new[] { new ReviewFinding("one", null), new ReviewFinding("two", "src/a.cs") };
        var attempt = AttemptWith(new VerificationReport(null, []), Verdict(MergeRecommendation.NeedsOwner, findings));

        var notes = LadderNotes.For(attempt);

        Assert.Equal(StageNote.Trusted("Review", "approved, needs the owner, 2 non-blocking findings"), notes[0]);
    }

    [Fact]
    public void Fix_rounds_name_their_runs()
    {
        var attempt = AttemptWith(new VerificationReport(null, []), Verdict(MergeRecommendation.MergeAsIs, []));
        attempt.Fixes.Add(Report(1));
        attempt.Fixes.Add(Report(2));

        var notes = LadderNotes.For(attempt);

        Assert.Equal(StageNote.Trusted("Fix rounds", "2 (t1-20261210080910-fix-1, t1-20261210080910-fix-2)"), notes[^1]);
    }

    private static Attempt AttemptWith(VerificationReport report, ReviewVerdict verdict) =>
        new(new Claim(
            new QueuedTask(new TaskKey(1), SampleRun.Task(), RepositoryId.Parse("acme/widgets"), BranchName.Parse("main")),
            new Lease(new TaskKey(1), 1, "w1")))
        {
            Verification = report,
            Verdict = verdict,
        };

    private static ReviewVerdict Verdict(MergeRecommendation recommendation, IReadOnlyList<ReviewFinding> findings) =>
        ReviewVerdict.Create(ReviewApproval.Approve, [], recommendation, findings);

    private static RunReport Report(int sequence)
    {
        var report = SampleRun.Report(RunOutcome.Committed, SampleRun.Agent());
        var identity = report.Record.Identity with
        {
            Run = RunId.For(TaskId.Parse("t1"), new DateTimeOffset(2026, 12, 10, 8, 9, 10, TimeSpan.Zero), RunRole.Fix, sequence),
            Kind = RunKind.Fix,
        };
        return report with { Record = report.Record with { Identity = identity } };
    }
}
