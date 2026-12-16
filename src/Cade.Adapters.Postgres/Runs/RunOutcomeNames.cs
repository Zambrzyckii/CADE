using Cade.Domain.Runs;

namespace Cade.Adapters.Postgres.Runs;

internal static class RunOutcomeNames
{
    public static string ToDb(RunOutcome outcome) => outcome switch
    {
        RunOutcome.Committed => "committed",
        RunOutcome.NoChanges => "no_changes",
        RunOutcome.AgentFailed => "agent_failed",
        RunOutcome.TimedOut => "timed_out",
        RunOutcome.OrchestratorError => "orchestrator_error",
        RunOutcome.SecretDetected => "secret_detected",
        RunOutcome.Cancelled => "cancelled",
        RunOutcome.Reviewed => "reviewed",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    };
}
