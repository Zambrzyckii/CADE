namespace Cade.Application.Agents.RoleSettings;

public sealed record RoleValues(string Model, string Effort, int MaxTurns, decimal MaxBudgetUsd, int TimeoutSeconds)
{
    public static RoleValues From(AgentProfileOptions options) => new(
        Model: options.Model,
        Effort: options.Effort,
        MaxTurns: options.MaxTurns,
        MaxBudgetUsd: options.MaxBudgetUsd,
        TimeoutSeconds: options.TimeoutSeconds);
}
