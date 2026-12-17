using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public static class FollowUpTransitions
{
    public static StageResult? FailureOf(RunReport report, string label)
    {
        if (report.RecordLocation is null)
        {
            return StageResult.To(TaskState.NeedsHuman, report.Record.Result.Errors[^1]);
        }

        return report.Outcome switch
        {
            RunOutcome.Committed or RunOutcome.Reviewed => null,
            RunOutcome.NoChanges => StageResult.To(TaskState.NeedsHuman, $"{label} made no changes"),
            RunOutcome.AgentFailed => StageResult.To(TaskState.NeedsHuman, $"{label} failed ({FailureText(report.Record)})"),
            RunOutcome.TimedOut => StageResult.To(TaskState.NeedsHuman, $"{label} timed out"),
            RunOutcome.SecretDetected => StageResult.To(TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            RunOutcome.OrchestratorError =>
                StageResult.To(TaskState.NeedsHuman, $"orchestrator error in {label}: {RunReportText.FirstError(report.Record)}"),
            RunOutcome.Cancelled => StageResult.Cancelled,
            // Fix runs start FromWorkspace and review runs create no workspace, so no follow-up run can end with BranchMoved.
            RunOutcome.BranchMoved => throw new InvalidOperationException($"A follow-up run cannot end with {report.Outcome}."),
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
    }

    private static string FailureText(RunRecord record) =>
        record.Result.Errors.Count > 0 ? record.Result.Errors[0] : RunReportText.AgentFailure(record);
}
