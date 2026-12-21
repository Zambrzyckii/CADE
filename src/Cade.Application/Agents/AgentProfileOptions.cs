namespace Cade.Application.Agents;

public sealed class AgentProfileOptions
{
    public const string AgentSectionName = "Cade:Agent";
    public const string ReviewSectionName = "Cade:Review";

    public static IReadOnlyList<string> SectionNames { get; } = [AgentSectionName, ReviewSectionName];

    public string Model { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public int TimeoutSeconds { get; set; }
}
