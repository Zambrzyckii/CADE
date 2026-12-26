using Cade.Application.Agents;

namespace Cade.Tests.Application.Agents;

public sealed class AgentProfileOptionsTests
{
    [Fact]
    public void Every_broken_rule_names_the_section_of_its_profile()
    {
        var result = new AgentProfileOptionsValidator().Validate(
            AgentProfileOptions.ReviewSectionName, new AgentProfileOptions { Model = " " });

        Assert.Equal(
            [
                "Cade:Review:Model must not be empty.",
                "Cade:Review:Effort must be one of low, medium, high, xhigh, max.",
                "Cade:Review:MaxTurns must be at least 1.",
                "Cade:Review:MaxBudgetUsd must be above 0.",
                "Cade:Review:TimeoutSeconds must be at least 1.",
            ],
            result.Failures);
    }
}
