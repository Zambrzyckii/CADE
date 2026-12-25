using Cade.Application.Runs.Events;
using Cade.Domain.Runs;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel;

/// <summary>The stored tasks, nights and ended runs decide which run works now, and an event alone makes nothing live.</summary>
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
            { Content: RunEventContent.TaskRunStarted start } first =>
                HoldsItsAttempt(start, active) && !HasLaterRun(start, first.At, held),
            { Content: RunEventContent.JobRunStarted start } =>
                nights.Any(night => night.Job == start.Job && night.Outcome is null && !night.IsWindowOver),
            _ => false,
        };
        return isLive ? RunLiveness.Live : RunLiveness.Interrupted;
    }

    private static bool HoldsItsAttempt(RunEventContent.TaskRunStarted start, IReadOnlyList<ActiveTaskRow> active) =>
        active.Any(task =>
            task.Id == start.Task && task.State.IsLeased && task.HasLiveLease && task.Attempt == start.Attempt);

    private static bool HasLaterRun(
        RunEventContent.TaskRunStarted start, DateTimeOffset startedAt, IReadOnlyCollection<RunSummary> held) =>
        held.Any(other =>
            other.Started is { Content: RunEventContent.TaskRunStarted next } first
            && next.Task == start.Task
            && next.Attempt == start.Attempt
            && first.At > startedAt);
}
