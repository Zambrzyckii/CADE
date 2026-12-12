namespace Cade.Domain.Agents;

public sealed record SessionStarted(string SessionId, string Model, string? CliVersion) : AgentEvent;
