namespace Apss.Worker.Agent;

public abstract record AgentEvent;

public sealed record SessionStarted(string SessionId, string Model, string? ClaudeCodeVersion) : AgentEvent;

public sealed record ToolCalled(string ToolName) : AgentEvent;

public sealed record RunFinished(
    string SessionId,
    string Subtype,
    bool IsError,
    int NumTurns,
    decimal? TotalCostUsd,
    long? DurationMs,
    string? StopReason) : AgentEvent;
