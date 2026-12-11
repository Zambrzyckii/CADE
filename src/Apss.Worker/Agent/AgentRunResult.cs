namespace Apss.Worker.Agent;

public sealed record AgentRunResult(
    SessionStarted? Session,
    RunFinished? Finished,
    int ToolCalls,
    long? ExitCode,
    bool TimedOut,
    TimeSpan Duration);
