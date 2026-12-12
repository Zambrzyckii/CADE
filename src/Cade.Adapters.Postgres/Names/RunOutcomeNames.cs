using Cade.Domain.Runs;

namespace Cade.Adapters.Postgres;

internal static class RunOutcomeNames
{
    public static string ToDb(RunOutcome outcome) => outcome switch
    {
        RunOutcome.NoChanges => "no_changes",
        RunOutcome.AgentFailed => "agent_failed",
        RunOutcome.TimedOut => "timed_out",
        RunOutcome.OrchestratorError => "orchestrator_error",
        RunOutcome.SecretDetected => "secret_detected",
        RunOutcome.Cancelled => "cancelled",
        RunOutcome.PullRequestOpened => throw new InvalidOperationException("A run that opened a pull request is not stored."),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    };
}
