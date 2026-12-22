namespace Cade.Application.Agents;

public sealed record AgentProfile(
    string Model, string Effort, int MaxTurns, decimal MaxBudgetUsd, TimeSpan Timeout, AnswerKind? Answer)
{
    public AgentInvocation ToInvocation(string prompt) => new(prompt, Model, Effort, MaxTurns, MaxBudgetUsd, Answer);
}
