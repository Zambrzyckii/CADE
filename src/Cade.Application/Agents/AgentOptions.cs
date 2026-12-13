namespace Cade.Application.Agents;

public sealed class AgentOptions
{
    public const string SectionName = "Cade:Agent";

    public string Model { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public int TimeoutSeconds { get; set; }

    public AgentProfile ToProfile() => new(Model, MaxTurns, MaxBudgetUsd, TimeSpan.FromSeconds(TimeoutSeconds), false);
}
