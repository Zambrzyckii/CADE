namespace Cade.Application.Agents;

public sealed class AgentProfileOptions
{
    public const string AgentSectionName = "Cade:Agent";
    public const string ReviewSectionName = "Cade:Review";
    public const string PlanSectionName = "Cade:Plan";
    public const string SweepSectionName = "Cade:Sweep";

    public static IReadOnlyList<string> SectionNames { get; } =
        [AgentSectionName, ReviewSectionName, PlanSectionName, SweepSectionName];

    public string Model { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public int TimeoutSeconds { get; set; }
}
