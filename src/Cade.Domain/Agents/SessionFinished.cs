namespace Cade.Domain.Agents;

public sealed record SessionFinished(
    string SessionId,
    string Subtype,
    bool IsError,
    int NumTurns,
    decimal? TotalCostUsd,
    long? DurationMs,
    string? StopReason) : AgentEvent;
