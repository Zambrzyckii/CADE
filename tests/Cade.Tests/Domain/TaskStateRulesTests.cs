using Cade.Domain.Tasks;

namespace Cade.Tests.Domain;

public sealed class TaskStateRulesTests
{
    [Fact]
    public void Leased_states_are_the_worker_steps()
    {
        Assert.Equal(
            [TaskState.Running, TaskState.Verifying, TaskState.Reviewing, TaskState.Fixing, TaskState.Gated],
            TaskStateRules.Leased);
        Assert.All(TaskStateRules.Leased, state => Assert.True(state.IsLeased));
    }

    [Fact]
    public void Delivering_is_not_leased()
    {
        Assert.False(TaskState.Delivering.IsLeased);
        Assert.DoesNotContain(TaskState.Delivering, TaskStateRules.Leased);
    }
}
