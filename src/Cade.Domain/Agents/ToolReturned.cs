namespace Cade.Domain.Agents;

public sealed record ToolReturned(string CallId, bool IsError) : AgentEvent;
