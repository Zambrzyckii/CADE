using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks.Stages;

public static class ImplementTransitions
{
    public static readonly TimeSpan ErrorRetryDelay = TimeSpan.FromSeconds(60);

    public static StageResult For(RunReport report)
    {
        if (report.Save is not SaveResult.Saved)
        {
            return report.Save is SaveResult.NotSaved notSaved
                ? new StageResult.Transition(TaskState.NeedsHuman, notSaved.Reason)
                : throw new InvalidOperationException($"Unknown save result {report.Save.GetType().Name}.");
        }

        return report.Outcome switch
        {
            RunOutcome.Committed => new StageResult.Transition(TaskState.Verifying),
            RunOutcome.NoChanges => new StageResult.Transition(TaskState.NeedsHuman, "agent made no changes"),
            RunOutcome.AgentFailed => new StageResult.Transition(
                TaskState.NeedsHuman, $"agent failed ({RunReportText.AgentFailure(report.Record)})"),
            RunOutcome.TimedOut => new StageResult.Transition(TaskState.NeedsHuman, "agent timed out"),
            RunOutcome.SecretDetected => new StageResult.Transition(
                TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            RunOutcome.OrchestratorError when report.Record.Telemetry is null => new StageResult.Requeue(
                $"orchestrator error before the agent: {RunReportText.FirstError(report.Record)}", ErrorRetryDelay,
                SpendsAttempt: true),
            RunOutcome.OrchestratorError => new StageResult.Transition(
                TaskState.NeedsHuman, $"orchestrator error: {RunReportText.FirstError(report.Record)}"),
            RunOutcome.Cancelled => new StageResult.Cancelled(),
            RunOutcome.BranchMoved => new StageResult.Transition(TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
    }
}
