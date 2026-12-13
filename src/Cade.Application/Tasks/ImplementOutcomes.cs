using System.Globalization;
using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks;

public static class ImplementOutcomes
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
            RunOutcome.AgentFailed => TaskStepResult.To(TaskState.NeedsHuman, $"agent failed ({AgentFailure(report.Record)})"),
            RunOutcome.TimedOut => TaskStepResult.To(TaskState.NeedsHuman, "agent timed out"),
            RunOutcome.SecretDetected => TaskStepResult.To(TaskState.NeedsHuman, FirstError(report.Record)),
            RunOutcome.OrchestratorError when report.Record.Agent is null =>
                TaskStepResult.Retry($"orchestrator error before the agent: {FirstError(report.Record)}", ErrorRetryDelay),
            RunOutcome.OrchestratorError => TaskStepResult.To(TaskState.NeedsHuman, $"orchestrator error: {FirstError(report.Record)}"),
            RunOutcome.Cancelled => TaskStepResult.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
    }

    private static string FirstError(RunRecord record) =>
        record.Result.Errors.Count > 0 ? record.Result.Errors[0] : "no error was recorded";

    private static string AgentFailure(RunRecord record)
    {
        if (record.Agent?.Finished is { Subtype.Length: > 0 } finished)
        {
            return finished.Subtype;
        }

        return record.Agent?.ExitCode is { } code
            ? string.Create(CultureInfo.InvariantCulture, $"exit {code}")
            : "no result";
    }
}
