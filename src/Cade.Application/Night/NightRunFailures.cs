using System.Diagnostics.CodeAnalysis;
using Cade.Application.Runs;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Runs;

namespace Cade.Application.Night;

internal static class NightRunFailures
{
    /// <summary>
    /// True for a run that did not start or whose record was not saved, so nothing of it can be stored.
    /// Any other run gives its report, whatever its outcome.
    /// </summary>
    public static bool TryFail(
        RunKind kind, RunServiceResult ran, [NotNullWhen(false)] out RunReport? report,
        [NotNullWhen(true)] out NightRunResult.Failed? failure)
    {
        report = null;
        failure = null;
        switch (ran)
        {
            case RunServiceResult.OversizedPrompt oversized:
                failure = new NightRunResult.Failed($"{RunKindNames.Name(kind)} did not start, {oversized.Problem}");
                return true;
            case RunServiceResult.Finished { Report: { Save: SaveResult.NotSaved notSaved } unsaved }:
                failure = new NightRunResult.Unrecorded($"{EndOf(unsaved)}, {notSaved.Reason}");
                return true;
            case RunServiceResult.Finished finished:
                report = finished.Report;
                return false;
            default:
                throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}.");
        }
    }

    public static string ReasonOf(RunReport report) => report.Outcome == RunOutcome.TimedOut
        ? EndOf(report)
        : $"{EndOf(report)} ({FollowUpTransitions.FailureText(report.Record)})";

    private static string EndOf(RunReport report) =>
        $"{RunKindNames.Name(report.Record.Identity.Kind)} ended {RunOutcomeNames.Name(report.Outcome)}";
}
