using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Queue.Leases;

public static class OwnerStop
{
    public const string Reason = "stopped by the owner";

    // The old run can live until its next renewal and then saves its record, so the page offers a retry after this wait.
    public static readonly TimeSpan RetryWait = TimeSpan.FromMinutes(1);

    public static IReadOnlyList<TaskState> States { get; } = [TaskState.Queued, .. TaskStates.Leased];

    public static bool Takes(TaskState state) => States.Contains(state);

    public static bool IsStopped(TaskState state, string? reason) => state == TaskState.NeedsHuman && reason == Reason;
}
