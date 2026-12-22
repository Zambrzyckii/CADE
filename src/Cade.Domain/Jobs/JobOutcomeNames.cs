namespace Cade.Domain.Jobs;

public static class JobOutcomeNames
{
    private static readonly EnumNames<JobOutcome> Table = new(new Dictionary<JobOutcome, string>
    {
        [JobOutcome.Done] = "done",
        [JobOutcome.GateClosed] = "gate_closed",
        [JobOutcome.PreflightFailed] = "preflight_failed",
        [JobOutcome.NoSweepSkill] = "no_sweep_skill",
        [JobOutcome.CapReached] = "cap_reached",
        [JobOutcome.WindowEnded] = "window_ended",
        [JobOutcome.Failed] = "failed",
    });

    public static string Name(JobOutcome outcome) => Table.Name(outcome);

    public static JobOutcome Parse(string name) => Table.Parse(name);

    public static bool TryParse(string name, out JobOutcome outcome) => Table.TryParse(name, out outcome);
}
