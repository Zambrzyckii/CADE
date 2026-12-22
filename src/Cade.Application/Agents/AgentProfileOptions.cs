namespace Cade.Application.Agents;

public sealed class AgentProfileOptions
{
    public const string AgentSectionName = "Cade:Agent";
    public const string ReviewSectionName = "Cade:Review";
    public const string PlanSectionName = "Cade:Plan";
    public const string SweepSectionName = "Cade:Sweep";
    public const string TriageSectionName = "Cade:Triage";

    public static IReadOnlyList<string> SectionNames { get; } =
        [AgentSectionName, ReviewSectionName, PlanSectionName, SweepSectionName, TriageSectionName];

    public string Model { get; set; } = "";
    public string Effort { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public int TimeoutSeconds { get; set; }
}
