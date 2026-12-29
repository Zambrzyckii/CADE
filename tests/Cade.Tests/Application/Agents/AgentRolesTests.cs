using Cade.Application.Agents;
using Cade.Domain.Runs;

namespace Cade.Tests.Application.Agents;

public sealed class AgentRolesTests
{
    [Fact]
    public void Every_run_kind_has_a_role_and_every_role_a_section()
    {
        AgentRole[] roles =
        [
            AgentRole.Writer, AgentRole.Reviewer, AgentRole.Writer, AgentRole.Planner, AgentRole.Sweep, AgentRole.Triage,
        ];

        Assert.Equal(roles, Enum.GetValues<RunKind>().Select(AgentRoles.Of));
        Assert.Equal(AgentProfileOptions.SectionNames, AgentRoles.All.Select(AgentRoles.SectionOf));
    }
}
