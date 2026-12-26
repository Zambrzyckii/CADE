using Cade.Application.Runs.Events;
using Cade.Domain.Runs;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Panel.LiveView;

public static class LiveRuns
{
    public static RunLiveness Of(
        RunSummary run, IReadOnlyCollection<RunSummary> held, IReadOnlySet<RunId> ended,
        IReadOnlyList<ActiveTaskRow> active, IReadOnlyList<NightRow> nights)
    {
        if (ended.Contains(run.Run))
        {
            return RunLiveness.Ended;
        }

        var isLive = run.Started switch
        {
            { Content: RunEventContent.TaskRunStarted start } first => IsLiveTaskRun(start, first.At, active, held),
            { Content: RunEventContent.JobRunStarted start } => IsLiveJobRun(start, nights),
            _ => false,
        };
        return isLive ? RunLiveness.Live : RunLiveness.Interrupted;
    }

    private static bool IsLiveTaskRun(
        RunEventContent.TaskRunStarted start, DateTimeOffset startedAt, IReadOnlyList<ActiveTaskRow> active,
        IReadOnlyCollection<RunSummary> held) =>
        HoldsItsAttempt(start, active) && !HasLaterRun(start, startedAt, held);

    private static bool IsLiveJobRun(RunEventContent.JobRunStarted start, IReadOnlyList<NightRow> nights) =>
        nights.Any(night => night.Job == start.Job && night.Outcome is null && !night.IsWindowOver);

    private static bool HoldsItsAttempt(RunEventContent.TaskRunStarted start, IReadOnlyList<ActiveTaskRow> active) =>
        active.Any(task =>
            task.Id == start.Task && task.State.IsLeased && task.HasLiveLease && task.Attempt == start.Attempt);

    private static bool HasLaterRun(
        RunEventContent.TaskRunStarted start, DateTimeOffset startedAt, IReadOnlyCollection<RunSummary> held) =>
        held.Any(other => IsLaterRun(other, start, startedAt));

    private static bool IsLaterRun(RunSummary other, RunEventContent.TaskRunStarted start, DateTimeOffset startedAt)
    {
        if (other.Started is not { Content: RunEventContent.TaskRunStarted next } first)
        {
            return false;
        }

        var isSameAttempt = next.Task == start.Task && next.Attempt == start.Attempt;

        return isSameAttempt && first.At > startedAt;
    }
}
