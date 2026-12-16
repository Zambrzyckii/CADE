using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public static class ImplementTransitions
{
    public static readonly TimeSpan ErrorRetryDelay = TimeSpan.FromSeconds(60);

    public static TaskStepResult For(RunReport report)
    {
        if (report.RecordLocation is null)
        {
            return TaskStepResult.To(TaskState.NeedsHuman, report.Record.Result.Errors[^1]);
        }

        return report.Outcome switch
        {
            RunOutcome.Committed => TaskStepResult.To(TaskState.Verifying),
            RunOutcome.NoChanges => TaskStepResult.To(TaskState.NeedsHuman, "agent made no changes"),
            RunOutcome.AgentFailed => TaskStepResult.To(TaskState.NeedsHuman, $"agent failed ({RunReportText.AgentFailure(report.Record)})"),
            RunOutcome.TimedOut => TaskStepResult.To(TaskState.NeedsHuman, "agent timed out"),
            RunOutcome.SecretDetected => TaskStepResult.To(TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            RunOutcome.OrchestratorError when report.Record.Agent is null =>
                TaskStepResult.Retry($"orchestrator error before the agent: {RunReportText.FirstError(report.Record)}", ErrorRetryDelay),
            RunOutcome.OrchestratorError => TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error: {RunReportText.FirstError(report.Record)}"),
            RunOutcome.Cancelled => TaskStepResult.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
    }
}
