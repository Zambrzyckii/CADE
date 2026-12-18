namespace Cade.Domain.Tasks;

public static class TaskStates
{
    public static IReadOnlyList<TaskState> Leased { get; } =
        [TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Fixing, TaskState.Gated];

    extension(TaskState state)
    {
        public bool IsLeased => Leased.Contains(state);

        public string Name => TaskStateNames.Name(state);
    }
}
