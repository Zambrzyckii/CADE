namespace Cade.Worker.Runs;

public enum RunOutcome
{
    PullRequestOpened,
    NoChanges,
    AgentFailed,
    TimedOut,
    OrchestratorError,
}
