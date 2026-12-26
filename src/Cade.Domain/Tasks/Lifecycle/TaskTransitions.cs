namespace Cade.Domain.Tasks.Lifecycle;

public static class TaskTransitions
{
    private static readonly Dictionary<TaskState, TaskState[]> Allowed = new()
    {
        [TaskState.Queued] = [TaskState.Running, TaskState.NeedsHuman, TaskState.Closed],
        [TaskState.Running] =
        [
            TaskState.Verifying, TaskState.AwaitingAnswer, TaskState.NeedsHuman, TaskState.Queued, TaskState.AwaitingDecision,
            TaskState.Delivered,
        ],
        [TaskState.Verifying] = [TaskState.Reviewing, TaskState.Fixing, TaskState.NeedsHuman, TaskState.Queued],
        [TaskState.Reviewing] = [TaskState.Gated, TaskState.Fixing, TaskState.NeedsHuman, TaskState.Queued],
        [TaskState.Fixing] = [TaskState.Verifying, TaskState.NeedsHuman, TaskState.Queued],
        [TaskState.Gated] = [TaskState.Delivering, TaskState.AwaitingDecision, TaskState.NeedsHuman, TaskState.Queued],
        [TaskState.AwaitingDecision] = [TaskState.Closed, TaskState.Queued, TaskState.NeedsHuman],
        [TaskState.AwaitingAnswer] = [TaskState.Queued, TaskState.Closed],
        [TaskState.Delivering] = [TaskState.Delivered, TaskState.NeedsHuman],
        [TaskState.Delivered] = [TaskState.Queued, TaskState.Closed],
        [TaskState.NeedsHuman] = [TaskState.Queued, TaskState.Closed],
        [TaskState.Closed] = [],
    };

    public static IReadOnlyCollection<(TaskState From, TaskState To)> All { get; } =
        [.. Allowed.SelectMany(entry => entry.Value.Select(to => (entry.Key, to)))];

    public static bool IsAllowed(TaskState from, TaskState to) =>
        Allowed.TryGetValue(from, out var next) && next.Contains(to);

    public static void Ensure(TaskState from, TaskState to)
    {
        if (!IsAllowed(from, to))
        {
            throw new InvalidOperationException($"Task state cannot change from {from} to {to}.");
        }
    }
}
