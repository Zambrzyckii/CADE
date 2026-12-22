using Cade.Application.Runs;
using Cade.Domain.Planning;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public static class PlanTransitions
{
    public const string RejectedTwice = "split rejected twice, write the issues yourself or /retry with a hint";

    // AnswerStep finishes a clean session without an answer as AgentFailed with PlanKind.NoSplit as its first error, so a
    // planned run always holds one and the failure reason names the missing split.
    // A refused split spends the attempt and goes back to the planner with its problems once. previousProblems says that
    // this attempt was that second chance.
    public static StageResult For(RunReport report, bool previousProblems, Func<SplitProposal, StageResult.Propose> propose)
    {
        if (report is { Save: SaveResult.Saved, Outcome: RunOutcome.AgentFailed })
        {
            return new StageResult.Transition(
                TaskState.NeedsHuman, $"agent failed ({FollowUpTransitions.FailureText(report.Record)})");
        }

        if (report.Save is not SaveResult.Saved || report.Outcome != RunOutcome.Planned)
        {
            return ImplementTransitions.For(report);
        }

        return report.Record.Telemetry?.Answer switch
        {
            SplitAnswer.Accepted accepted => propose(accepted.Proposal),
            SplitAnswer.Refused refused when previousProblems => new StageResult.Transition(
                TaskState.NeedsHuman, $"the planner returned an invalid split twice: {FirstProblem(refused)}"),
            SplitAnswer.Refused refused => new StageResult.Requeue(
                $"the planner returned an invalid split: {FirstProblem(refused)}", TimeSpan.Zero, SpendsAttempt: true),
            _ => throw new InvalidOperationException($"The plan run {report.Record.Identity.Run} finished without a split."),
        };
    }

    private static string FirstProblem(SplitAnswer.Refused refused) =>
        refused.Problems.Count > 0 ? refused.Problems[0] : "no problem was named";
}
