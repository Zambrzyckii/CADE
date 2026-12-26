using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Domain.Tasks.Lifecycle;

public sealed class TaskTransitionsTests
{
    public static TheoryData<TaskState> LeasedStates() => new(TaskStates.Leased);

    [Fact]
    public void Happy_path_is_allowed()
    {
        TaskState[] path =
        [
            TaskState.Queued, TaskState.Running, TaskState.Verifying, TaskState.Reviewing,
            TaskState.Gated, TaskState.Delivering, TaskState.Delivered,
        ];

        for (var i = 0; i < path.Length - 1; i++)
        {
            Assert.True(TaskTransitions.IsAllowed(path[i], path[i + 1]), $"{path[i]} to {path[i + 1]}");
        }
    }

    [Fact]
    public void Fix_loop_is_allowed()
    {
        Assert.True(TaskTransitions.IsAllowed(TaskState.Verifying, TaskState.Fixing));
        Assert.True(TaskTransitions.IsAllowed(TaskState.Reviewing, TaskState.Fixing));
        Assert.True(TaskTransitions.IsAllowed(TaskState.Fixing, TaskState.Verifying));
    }

    [Theory]
    [MemberData(nameof(LeasedStates))]
    public void Every_leased_state_can_return_to_queued_or_go_to_needs_human(TaskState state)
    {
        Assert.True(TaskTransitions.IsAllowed(state, TaskState.Queued));
        Assert.True(TaskTransitions.IsAllowed(state, TaskState.NeedsHuman));
    }

    [Fact]
    public void Queued_task_can_go_to_needs_human()
    {
        Assert.True(TaskTransitions.IsAllowed(TaskState.Queued, TaskState.NeedsHuman));
    }

    [Fact]
    public void Running_cannot_skip_to_delivering()
    {
        Assert.False(TaskTransitions.IsAllowed(TaskState.Running, TaskState.Delivering));
    }

    [Fact]
    public void Closed_has_no_way_out()
    {
        Assert.All(Enum.GetValues<TaskState>(), next => Assert.False(TaskTransitions.IsAllowed(TaskState.Closed, next)));
    }

    [Fact]
    public void Ensure_names_both_states()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TaskTransitions.Ensure(TaskState.Running, TaskState.Delivering));

        Assert.Contains("Running", ex.Message);
        Assert.Contains("Delivering", ex.Message);
    }

    [Fact]
    public void Table_has_35_transitions()
    {
        Assert.Equal(35, TaskTransitions.All.Count);
    }

    [Fact]
    public void Delivered_task_can_return_to_queued_for_a_fix()
    {
        Assert.True(TaskTransitions.IsAllowed(TaskState.Delivered, TaskState.Queued));
    }

    [Fact]
    public void Delivered_task_cannot_go_to_running()
    {
        Assert.False(TaskTransitions.IsAllowed(TaskState.Delivered, TaskState.Running));
    }
}
