using System.Diagnostics.CodeAnalysis;
using Cade.Application.Runs;
using Cade.Domain.Runs;
using Cade.Domain.Runs.Record;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks.Stages;

public static class FollowUpTransitions
{
    /// <summary>
    /// The arm for <see cref="RunOutcome.BranchMoved"/> throws, because no follow-up run can end with that outcome.
    /// A fix run starts from the workspace of an earlier run and a review run creates none.
    /// </summary>
    public static bool TryFail(RunReport report, string label, [NotNullWhen(true)] out StageResult? failure)
    {
        if (report.Save is not SaveResult.Saved)
        {
            failure = report.Save is SaveResult.NotSaved notSaved
                ? new StageResult.Transition(TaskState.NeedsHuman, notSaved.Reason)
                : throw new InvalidOperationException($"Unknown save result {report.Save.GetType().Name}.");
            return true;
        }

        failure = report.Outcome switch
        {
            RunOutcome.Committed or RunOutcome.Reviewed => null,
            RunOutcome.NoChanges => new StageResult.Transition(TaskState.NeedsHuman, $"{label} made no changes"),
            RunOutcome.AgentFailed => new StageResult.Transition(
                TaskState.NeedsHuman, $"{label} failed ({FailureText(report.Record)})"),
            RunOutcome.TimedOut => new StageResult.Transition(TaskState.NeedsHuman, $"{label} timed out"),
            RunOutcome.SecretDetected => new StageResult.Transition(
                TaskState.NeedsHuman, RunReportText.FirstError(report.Record)),
            RunOutcome.OrchestratorError => new StageResult.Transition(
                TaskState.NeedsHuman, $"orchestrator error in {label}: {RunReportText.FirstError(report.Record)}"),
            RunOutcome.Cancelled => new StageResult.Cancelled(),
            RunOutcome.BranchMoved => throw new InvalidOperationException($"A follow-up run cannot end with {report.Outcome}."),
            _ => throw new ArgumentOutOfRangeException(nameof(report), report.Outcome, null),
        };
        return failure is not null;
    }

    internal static string FailureText(RunRecord record) =>
        record.Result.Errors.Count > 0 ? record.Result.Errors[0] : RunReportText.AgentFailure(record);
}
