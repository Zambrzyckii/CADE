using Cade.Domain.Tasks;

namespace Cade.Adapters.Postgres.Queue;

internal static class TaskStateNames
{
    public static string ToDb(TaskState state) => state switch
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

    public static TaskState Parse(string value)
    {
        foreach (var state in Enum.GetValues<TaskState>())
        {
            if (ToDb(state) == value)
            {
                return state;
            }
        }

        throw new InvalidOperationException($"Unknown task state '{value}' in the database.");
    }
}
