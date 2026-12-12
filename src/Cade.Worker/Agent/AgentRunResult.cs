using Cade.Domain.Agents;

namespace Cade.Worker.Agent;

public sealed record AgentRunResult(
    SessionStarted? Session,
    SessionFinished? Finished,
    int ToolCalls,
    long? ExitCode,
    bool TimedOut,
    TimeSpan Duration);
