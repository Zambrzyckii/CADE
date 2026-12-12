namespace Cade.Domain.Agents;

public sealed record ToolCalled(string ToolName) : AgentEvent;
