namespace Cade.Application.Agents;

public sealed record AgentProfile(string Model, int MaxTurns, decimal MaxBudgetUsd, TimeSpan Timeout, bool RequestsVerdict)
{
    public AgentInvocation ToInvocation(string prompt) => new(prompt, Model, MaxTurns, MaxBudgetUsd, RequestsVerdict);
}
