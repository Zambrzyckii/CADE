using Cade.Domain.Runs;

namespace Cade.Application.Agents;

public static class AgentRoles
{
    public static IReadOnlyList<AgentRole> All { get; } = Enum.GetValues<AgentRole>();

    public static AgentRole Of(RunKind kind) => kind switch
    {
        RunKind.Implement or RunKind.Fix => AgentRole.Writer,
        RunKind.Review => AgentRole.Reviewer,
        RunKind.Plan => AgentRole.Planner,
        RunKind.Sweep => AgentRole.Sweep,
        RunKind.Triage => AgentRole.Triage,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown run kind."),
    };

    public static string SectionOf(AgentRole role) => role switch
    {
        AgentRole.Writer => AgentProfileOptions.AgentSectionName,
        AgentRole.Reviewer => AgentProfileOptions.ReviewSectionName,
        AgentRole.Planner => AgentProfileOptions.PlanSectionName,
        AgentRole.Sweep => AgentProfileOptions.SweepSectionName,
        AgentRole.Triage => AgentProfileOptions.TriageSectionName,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown agent role."),
    };
}
