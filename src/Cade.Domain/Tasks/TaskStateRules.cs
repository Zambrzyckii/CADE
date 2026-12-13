namespace Cade.Domain.Tasks;

public static class TaskStateRules
{
    public static IReadOnlyList<TaskState> Leased { get; } =
        [TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Fixing, TaskState.Gated];

    extension(TaskState state)
    {
        public bool IsLeased => Leased.Contains(state);

        public string Name => state switch
        {
            TaskState.Queued => "queued",
            TaskState.Running => "running",
            TaskState.Verifying => "verifying",
            TaskState.Reviewing => "reviewing",
            TaskState.Fixing => "fixing",
            TaskState.Gated => "gated",
            TaskState.AwaitingDecision => "awaiting_decision",
            TaskState.AwaitingAnswer => "awaiting_answer",
            TaskState.Delivering => "delivering",
            TaskState.Delivered => "delivered",
            TaskState.NeedsHuman => "needs_human",
            TaskState.Closed => "closed",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };
    }
}
