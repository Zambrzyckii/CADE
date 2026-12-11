namespace Apss.Worker.Runs;

public enum RunOutcome
{
    PullRequestOpened,
    NoChanges,
    AgentFailed,
    TimedOut,
    OrchestratorError,
}
