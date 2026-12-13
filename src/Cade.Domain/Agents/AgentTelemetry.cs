using Cade.Domain.Reviews;

namespace Cade.Domain.Agents;

public sealed record AgentTelemetry(
    SessionStarted? Session,
    SessionFinished? Finished,
    int ToolCalls,
    long? ExitCode,
    Termination Termination,
    ReviewVerdict? Verdict = null)
{
    public bool FinishedCleanly =>
        Termination == Termination.Exited && ExitCode == 0 && Finished is { IsError: false };
}
