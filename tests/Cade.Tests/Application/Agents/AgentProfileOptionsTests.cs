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

    [Theory]
    [InlineData(1001, 600, "Cade:Agent:MaxBudgetUsd must be at most 1000.")]
    [InlineData(2, 86_401, "Cade:Agent:TimeoutSeconds must be at most 86400.")]
    public void A_value_above_its_ceiling_fails_validation(int budgetUsd, int timeoutSeconds, string failure)
    {
        var options = new AgentProfileOptions
        {
            Model = "claude-sonnet-5-6",
            Effort = "high",
            MaxTurns = 30,
            MaxBudgetUsd = budgetUsd,
            TimeoutSeconds = timeoutSeconds,
        };

        var result = new AgentProfileOptionsValidator().Validate(AgentProfileOptions.AgentSectionName, options);

        Assert.Equal([failure], result.Failures);
    }
}
