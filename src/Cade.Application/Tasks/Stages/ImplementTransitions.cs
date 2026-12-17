using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public static class ImplementTransitions
{
    public static readonly TimeSpan ErrorRetryDelay = TimeSpan.FromSeconds(60);

    public static StageResult For(RunReport report)
    {
        if (report.RecordLocation is null)
        {
            return StageResult.To(TaskState.NeedsHuman, report.Record.Result.Errors[^1]);
        }

        return report.Outcome switch
        {
            RunOutcome.Committed => StageResult.To(TaskState.Verifying),
            RunOutcome.NoChanges => StageResult.To(TaskState.NeedsHuman, "agent made no changes"),
            RunOutcome.AgentFailed => StageResult.To(TaskState.NeedsHuman, $"agent failed ({RunReportText.AgentFailure(report.Record)})"),
            RunOutcome.TimedOut => StageResult.To(TaskState.NeedsHuman, "agent timed out"),
            RunOutcome.SecretDetected => StageResult.To(TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            RunOutcome.OrchestratorError when report.Record.Telemetry is null =>
                StageResult.Retry($"orchestrator error before the agent: {RunReportText.FirstError(report.Record)}", ErrorRetryDelay),
            RunOutcome.OrchestratorError => StageResult.To(TaskState.NeedsHuman, $"orchestrator error: {RunReportText.FirstError(report.Record)}"),
            RunOutcome.Cancelled => StageResult.Cancelled,
            RunOutcome.BranchMoved => StageResult.To(TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
    }
}
