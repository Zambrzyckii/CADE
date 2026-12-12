namespace Cade.Domain.Runs;

public enum RunOutcome
{
    PullRequestOpened,
    NoChanges,
    AgentFailed,
    TimedOut,
    OrchestratorError,
    SecretDetected,
    Cancelled,
}
