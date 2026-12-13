using Cade.Application.Agents;

namespace Cade.Application.Reviews;

public sealed class ReviewOptions
{
    public const string SectionName = "Cade:Review";

    public string Model { get; set; } = "";
    public int MaxTurns { get; set; }
    public decimal MaxBudgetUsd { get; set; }
    public int TimeoutSeconds { get; set; }

    public AgentProfile ToProfile() => new(Model, MaxTurns, MaxBudgetUsd, TimeSpan.FromSeconds(TimeoutSeconds), true);
}
