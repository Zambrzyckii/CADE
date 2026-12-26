using Cade.Application.Verification;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks;

public static class FixPolicy
{
    public const int MaxRounds = 2;

    private const int MaxReasonLength = 200;

    public static FixPolicyResult AfterVerification(VerificationReport report, int fixRounds, bool sizeRoundUsed)
    {
        if (report.Passed)
        {
            return new FixPolicyResult.Stop(new StageResult.Transition(TaskState.Reviewing));
        }

        var first = report.Failures[0];
        var size = report.Failures.FirstOrDefault(rung => rung.Rung == SizeLimitRung.RungName);
        if (size is not null && sizeRoundUsed)
        {
            return new FixPolicyResult.StopOversize(
                $"change is over the size limit after a fix round, split the task: {size.Summary}");
        }

        return fixRounds >= MaxRounds
            ? Stop($"verification failed after {MaxRounds} fix rounds: {first.Rung}: {first.Summary}")
            : new FixPolicyResult.StartFix(FixBriefs.For(report), size is not null);
    }

    public static FixPolicyResult AfterReview(ReviewVerdict verdict, int fixRounds)
    {
        if (verdict.Approval == ReviewApproval.Approve)
        {
            return new FixPolicyResult.Stop(new StageResult.Transition(TaskState.Gated));
        }

        return fixRounds >= MaxRounds
            ? Stop($"reviewer requested changes after {MaxRounds} fix rounds: {ShortReason(verdict.Reasons[0])}")
            : new FixPolicyResult.StartFix(FixBriefs.For(verdict), false);
    }

    private static FixPolicyResult.Stop Stop(string reason) => new(new StageResult.Transition(TaskState.NeedsHuman, reason));

    private static string ShortReason(string text) => Text.FirstLine(Text.OneLine(text), MaxReasonLength);
}
