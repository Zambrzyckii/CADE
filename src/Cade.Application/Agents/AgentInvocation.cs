namespace Cade.Application.Agents;

public sealed record AgentInvocation(
    string Prompt, string Model, string Effort, int MaxTurns, decimal MaxBudgetUsd, AnswerKind? Answer = null);
