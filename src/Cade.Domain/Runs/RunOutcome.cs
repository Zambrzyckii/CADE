namespace Cade.Domain.Runs;

public enum RunOutcome
{
    Committed,
    NoChanges,
    AgentFailed,
    TimedOut,
    OrchestratorError,
    SecretDetected,
    Cancelled,
    Reviewed,
    BranchMoved,
    Planned,
    Swept,
    Triaged,
}
