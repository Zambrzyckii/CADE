namespace Cade.Application.Intake.Labels;

public static class AgentLabels
{
    public const string Start = "agent";
    public const string NeedsSpec = "agent:needs-spec";
    public const string Routine = "agent:routine";
    public const string NeedsDecision = "agent:needs-decision";
    public const string AwaitingOwner = "agent:awaiting-owner";
    public const string Proposed = "agent:proposed";

    // Start is left out. CADE puts it on an issue of an approved split, and on one that the owner gives it in the panel.
    public static IReadOnlyList<string> Writable { get; } = [NeedsSpec, Routine, NeedsDecision, AwaitingOwner, Proposed];
}
