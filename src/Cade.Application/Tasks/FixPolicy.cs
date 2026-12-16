using Cade.Application.Verification;
using Cade.Application.Verification.Ladder.Rungs;
using Cade.Domain.Reviews;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public static class FixPolicy
{
    public const int MaxRounds = 2;

    private const int MaxReasonLength = 200;

    public static FixPolicyResult AfterVerification(VerificationReport report, int fixRounds, bool sizeRoundUsed)
    {
        if (report.Passed)
        {
            return new FixPolicyResult(TaskStepResult.To(TaskState.Reviewing), null, false);
        }

        var first = report.Failures[0];
        var sizeFailed = report.Failures.Any(rung => rung.Rung == SizeLimitRung.RungName);
        if (sizeFailed && sizeRoundUsed)
        {
            var size = report.Failures.First(rung => rung.Rung == SizeLimitRung.RungName);
            return Stop($"change is over the size limit after a fix round, split the task: {size.Summary}");
        }

        return fixRounds >= MaxRounds
            ? Stop($"verification failed after {MaxRounds} fix rounds: {first.Rung}: {first.Summary}")
            : new FixPolicyResult(TaskStepResult.To(TaskState.Fixing), FixBrief.For(report), sizeFailed);
    }

    public static FixPolicyResult AfterReview(ReviewVerdict verdict, int fixRounds)
    {
        if (verdict.Approval == ReviewApproval.Approve)
        {
            return new FixPolicyResult(TaskStepResult.To(TaskState.Gated), null, false);
        }

        return fixRounds >= MaxRounds
            ? Stop($"reviewer requested changes after {MaxRounds} fix rounds: {OneLine(verdict.Reasons[0])}")
            : new FixPolicyResult(TaskStepResult.To(TaskState.Fixing), FixBrief.For(verdict), false);
    }

    private static FixPolicyResult Stop(string reason) => new(TaskStepResult.To(TaskState.NeedsHuman, reason), null, false);

    private static string OneLine(string text)
    {
        var line = text.Replace('\r', ' ').Replace('\n', ' ');
        if (line.Length <= MaxReasonLength)
        {
            return line;
        }

        var length = char.IsHighSurrogate(line[MaxReasonLength - 1]) ? MaxReasonLength - 1 : MaxReasonLength;
        return line[..length];
    }
}
