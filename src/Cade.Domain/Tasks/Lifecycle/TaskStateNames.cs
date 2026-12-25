namespace Cade.Domain.Tasks.Lifecycle;

public static class TaskStateNames
{
    private static readonly EnumNames<TaskState> Table = new(new Dictionary<TaskState, string>
    {
        [TaskState.Queued] = "queued",
        [TaskState.Running] = "running",
        [TaskState.Verifying] = "verifying",
        [TaskState.Reviewing] = "reviewing",
        [TaskState.Fixing] = "fixing",
        [TaskState.Gated] = "gated",
        [TaskState.AwaitingDecision] = "awaiting_decision",
        [TaskState.AwaitingAnswer] = "awaiting_answer",
        [TaskState.Delivering] = "delivering",
        [TaskState.Delivered] = "delivered",
        [TaskState.NeedsHuman] = "needs_human",
        [TaskState.Closed] = "closed",
    });

    public static string Name(TaskState state) => Table.Name(state);

    public static TaskState Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out TaskState state) => Table.TryParse(name, out state);
}
