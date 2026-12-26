using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain.Repositories;

public sealed class AgentBranchTests
{
    [Theory]
    [InlineData("main")]
    [InlineData("feature/x")]
    [InlineData("agentx/1")]
    [InlineData("agent/")]
    public void Non_agent_branches_are_rejected(string branch)
    {
        var ex = Assert.Throws<InvalidInputException>(() => AgentBranch.Parse(branch));

        Assert.Equal($"Branch '{branch}' is invalid, it is not under 'agent/'.", ex.Message);
    }

    [Theory]
    [InlineData("agent/x:refs/heads/main")]
    [InlineData("agent/../main")]
    [InlineData("agent/Upper")]
    public void Branches_whose_name_is_not_a_task_id_are_rejected(string branch)
    {
        var ex = Assert.Throws<InvalidInputException>(() => AgentBranch.Parse(branch));

        Assert.Equal($"Branch '{branch}' is invalid, it is not 'agent/' followed by a task id.", ex.Message);
    }

    [Fact]
    public void Agent_branch_is_accepted()
    {
        Assert.Equal("agent/t1", AgentBranch.Parse("agent/t1").Value);
    }

    [Fact]
    public void For_builds_the_agent_branch()
    {
        Assert.Equal("agent/t1", AgentBranch.For(TaskId.Parse("t1")).Value);
    }

    [Fact]
    public void AgentBranch_rejects_a_branch_outside_agent()
    {
        var ex = Assert.Throws<InvalidInputException>(() => AgentBranch.Parse("main"));

        Assert.Equal("Branch 'main' is invalid, it is not under 'agent/'.", ex.Message);
    }
}
