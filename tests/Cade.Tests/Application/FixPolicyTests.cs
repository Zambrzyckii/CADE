using Cade.Application.Tasks;
using Cade.Application.Verification;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class FixPolicyTests
{
    private const string FailedVerification = "failed: ok (exit 1)";
    private const string FailedSize = "over the limit: 7 production files (limit 6)";

    public static TheoryData<string, int, bool, TaskState, string?> VerificationRows => new()
    {
        { "none", 0, false, TaskState.Reviewing, null },
        { "Verification", 0, false, TaskState.Fixing, null },
        { "Verification", 2, false, TaskState.NeedsHuman, "verification failed after 2 fix rounds: Verification: " + FailedVerification },
        { "Size limit", 0, false, TaskState.Fixing, null },
        {
            "Size limit", 1, true, TaskState.NeedsHuman,
            "change is over the size limit after a fix round, split the task: " + FailedSize
        },
        { "Size limit", 2, false, TaskState.NeedsHuman, "verification failed after 2 fix rounds: Size limit: " + FailedSize },
        { "Integrity recorded only", 0, false, TaskState.Reviewing, null },
    };

    [Theory]
    [MemberData(nameof(VerificationRows))]
    public void Verification_result_maps_to_the_next_state(
        string failedRungs, int fixRounds, bool sizeRoundUsed, TaskState next, string? reason)
    {
        var decision = FixPolicy.AfterVerification(ReportOf(failedRungs), fixRounds, sizeRoundUsed);

        Assert.Equal(next, decision.Result.Next);
        Assert.Equal(reason, decision.Result.Reason);
        Assert.Equal(next == TaskState.Fixing, decision.Brief is not null);
        Assert.Equal(failedRungs == "Size limit" && next == TaskState.Fixing, decision.UsesSizeRound);
    }

    [Fact]
    public void Approval_goes_to_the_gate()
    {
        var decision = FixPolicy.AfterReview(Verdict(ReviewApproval.Approve), 2);

        Assert.Equal(TaskState.Gated, decision.Result.Next);
        Assert.Null(decision.Brief);
    }

    [Fact]
    public void Request_for_changes_goes_to_fixing_while_rounds_remain()
    {
        var decision = FixPolicy.AfterReview(Verdict(ReviewApproval.RequestChanges, "Add the missing test"), 1);

        Assert.Equal(TaskState.Fixing, decision.Result.Next);
        Assert.Equal("## Review\n\nThe reviewer asked for these changes.\n\n- Add the missing test", decision.Brief);
        Assert.False(decision.UsesSizeRound);
    }

    [Fact]
    public void Request_for_changes_after_two_rounds_needs_the_owner()
    {
        var decision = FixPolicy.AfterReview(Verdict(ReviewApproval.RequestChanges, "Add the missing test", "Rename it"), 2);

        Assert.Equal(TaskState.NeedsHuman, decision.Result.Next);
        Assert.Equal("reviewer requested changes after 2 fix rounds: Add the missing test", decision.Result.Reason);
        Assert.Null(decision.Brief);
    }

    [Fact]
    public void Reason_in_a_task_reason_is_one_line()
    {
        var long_ = "first line\r\nsecond line " + new string('x', 400);

        var decision = FixPolicy.AfterReview(Verdict(ReviewApproval.RequestChanges, long_), FixPolicy.MaxRounds);

        const string prefix = "reviewer requested changes after 2 fix rounds: ";
        var reason = decision.Result.Reason!;
        Assert.StartsWith(prefix + "first line  second line xxx", reason);
        Assert.DoesNotContain('\n', reason);
        Assert.DoesNotContain('\r', reason);
        Assert.Equal(prefix.Length + 200, reason.Length);
    }

    private static VerificationReport ReportOf(string failedRungs)
    {
        var rungs = new List<RungResult>
        {
            new("Verification", RungStatus.Passed, "passed: ok", null, []),
            new("Integrity", RungStatus.Passed, "no rule fired", null, []),
            new("Size limit", RungStatus.Passed, "1 production files and 4 lines", null, []),
        };
        switch (failedRungs)
        {
            case "Verification":
                rungs[0] = new RungResult("Verification", RungStatus.Failed, FailedVerification, "### ok\nerror CS0103", []);
                break;
            case "Size limit":
                rungs[2] = new RungResult("Size limit", RungStatus.Failed, FailedSize, "Make a smaller change.", []);
                break;
            case "Integrity recorded only":
                rungs[1] = new RungResult("Integrity", RungStatus.Recorded, "rules fired: deleted-test-file (a)", null, ["deleted-test-file (a)"]);
                break;
        }

        return new VerificationReport(null, rungs);
    }

    private static ReviewVerdict Verdict(ReviewApproval approval, params string[] reasons) =>
        ReviewVerdict.Create(approval, reasons, MergeRecommendation.NeedsOwner, []);
}
