namespace Cade.Domain.Runs;

public static class RunOutcomeNames
{
    private static readonly EnumNames<RunOutcome> Table = new(new Dictionary<RunOutcome, string>
    {
        [RunOutcome.Committed] = "committed",
        [RunOutcome.NoChanges] = "no_changes",
        [RunOutcome.AgentFailed] = "agent_failed",
        [RunOutcome.TimedOut] = "timed_out",
        [RunOutcome.OrchestratorError] = "orchestrator_error",
        [RunOutcome.SecretDetected] = "secret_detected",
        [RunOutcome.Cancelled] = "cancelled",
        [RunOutcome.Reviewed] = "reviewed",
        [RunOutcome.BranchMoved] = "branch_moved",
        [RunOutcome.Planned] = "planned",
        [RunOutcome.Swept] = "swept",
        [RunOutcome.Triaged] = "triaged",
    });

    public static string Name(RunOutcome outcome) => Table.Name(outcome);

    public static RunOutcome Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out RunOutcome outcome) => Table.TryParse(name, out outcome);
}
