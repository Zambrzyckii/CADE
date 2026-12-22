namespace Cade.Domain.Jobs;

public enum JobOutcome
{
    Done,
    GateClosed,
    PreflightFailed,
    NoSweepSkill,
    CapReached,
    WindowEnded,
    Failed,
}
