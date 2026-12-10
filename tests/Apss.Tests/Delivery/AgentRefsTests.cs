using Apss.Worker.Delivery;

namespace Apss.Tests.Delivery;

public sealed class AgentRefsTests
{
    [Theory]
    [InlineData("main")]
    [InlineData("feature/x")]
    [InlineData("agentx/1")]
    [InlineData("agent/")]
    public void Non_agent_branches_are_rejected(string branch)
    {
        Assert.Throws<InvalidOperationException>(() => AgentRefs.EnsureAgentRef(branch));
    }

    [Fact]
    public void Agent_branch_is_accepted()
    {
        AgentRefs.EnsureAgentRef("agent/t1");
    }

    [Fact]
    public void ForTask_builds_the_agent_branch()
    {
        Assert.Equal("agent/t1", AgentRefs.ForTask("t1"));
    }
}
