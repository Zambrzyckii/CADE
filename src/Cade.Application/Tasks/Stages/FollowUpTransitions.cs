using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public static class FollowUpTransitions
{
    public static TaskStepResult? FailureOf(RunReport report, string label)
    {
        if (report.RecordLocation is null)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, report.Record.Result.Errors[^1]);
        }

        return report.Outcome switch
        {
            RunOutcome.Committed or RunOutcome.Reviewed => null,
            RunOutcome.NoChanges => TaskStepResult.To(TaskState.NeedsHuman, $"{label} made no changes"),
            RunOutcome.AgentFailed => TaskStepResult.To(TaskState.NeedsHuman, $"{label} failed ({FailureText(report.Record)})"),
            RunOutcome.TimedOut => TaskStepResult.To(TaskState.NeedsHuman, $"{label} timed out"),
            RunOutcome.SecretDetected => TaskStepResult.To(TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            RunOutcome.OrchestratorError =>
                TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error in {label}: {RunReportText.FirstError(report.Record)}"),
            RunOutcome.Cancelled => TaskStepResult.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
    }

    private static string FailureText(RunRecord record) =>
        record.Result.Errors.Count > 0 ? record.Result.Errors[0] : RunReportText.AgentFailure(record);
}
