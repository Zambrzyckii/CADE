namespace Cade.Domain.Tasks;

public static class TaskStateRules
{
    public static IReadOnlyList<TaskState> Leased { get; } =
        [TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Fixing, TaskState.Gated];

    extension(TaskState state)
    {
        public bool IsLeased => Leased.Contains(state);
    }
}
