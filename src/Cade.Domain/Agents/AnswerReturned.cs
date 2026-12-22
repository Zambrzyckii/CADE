namespace Cade.Domain.Agents;

public sealed record AnswerReturned(IStructuredAnswer Answer) : AgentEvent;
