using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Tests.Domain.Tasks.Lifecycle;

public sealed class TaskStatesTests
{
    [Fact]
    public void Leased_states_are_the_worker_steps()
    {
        Assert.Equal(
            [TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Fixing, TaskState.Gated],
            TaskStates.Leased);
        Assert.All(TaskStates.Leased, state => Assert.True(state.IsLeased));
    }

    [Fact]
    public void Delivering_is_not_leased()
    {
        Assert.False(TaskState.Delivering.IsLeased);
        Assert.DoesNotContain(TaskState.Delivering, TaskStates.Leased);
    }
}
