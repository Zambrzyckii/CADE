using Cade.Domain.Reviews;

namespace Cade.Domain.Agents;

public sealed record AgentTelemetry(
    SessionStarted? Session,
    SessionFinished? Finished,
    int ToolCalls,
    long? ExitCode,
    Termination Termination,
    IStructuredAnswer? Answer = null)
{
    public bool FinishedCleanly =>
        Termination == Termination.Exited && ExitCode == 0 && Finished is { IsError: false };

    public ReviewVerdict? Verdict => Answer as ReviewVerdict;
}
