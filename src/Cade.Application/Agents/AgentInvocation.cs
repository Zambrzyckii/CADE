namespace Cade.Application.Agents;

public sealed record AgentInvocation(
    string Prompt, string Model, int MaxTurns, decimal MaxBudgetUsd, bool RequestsVerdict = false);
