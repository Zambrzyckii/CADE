namespace Cade.Domain.Agents;

public sealed record ToolCalled(string ToolName, string? CallId, string? Detail) : AgentEvent;
