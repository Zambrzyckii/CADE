using Cade.Domain;

namespace Cade.Application.Agents;

public static class AgentRoleNames
{
    private static readonly EnumNames<AgentRole> Table = new(new Dictionary<AgentRole, string>
    {
        [AgentRole.Writer] = "writer",
        [AgentRole.Reviewer] = "reviewer",
        [AgentRole.Planner] = "planner",
        [AgentRole.Sweep] = "sweep",
        [AgentRole.Triage] = "triage",
    });

    public static string Name(AgentRole role) => Table.Name(role);

    public static AgentRole Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out AgentRole role) => Table.TryParse(name, out role);
}
