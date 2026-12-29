using Cade.Application.Agents;
using Cade.Domain.Runs;
using Cade.Panel.Api.Runs;

namespace Cade.Tests.Panel.Api.Runs;

public sealed class RoleWordsTests
{
    [Fact]
    public void Every_run_kind_has_the_role_word_of_its_agent_role()
    {
        foreach (var kind in Enum.GetValues<RunKind>())
        {
            Assert.Equal(AgentRoleNames.Name(AgentRoles.Of(kind)), RoleWords.RoleOf(kind));
        }
    }
}
