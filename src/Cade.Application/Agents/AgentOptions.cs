namespace Cade.Application.Agents;

public sealed class AgentOptions
{
    public const string SectionName = "Cade:Agent";

    public string Model { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public int TimeoutSeconds { get; set; }

    public TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds);

    public AgentInvocation ToInvocation(string prompt) => new(prompt, Model, MaxTurns, MaxBudgetUsd);
}
