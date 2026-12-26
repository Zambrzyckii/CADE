namespace Cade.Application.Intake.Labels;

public static class AgentLabels
{
    public const string Start = "agent";
    public const string NeedsSpec = "agent:needs-spec";
    public const string Routine = "agent:routine";
    public const string NeedsDecision = "agent:needs-decision";
    public const string AwaitingOwner = "agent:awaiting-owner";
    public const string Proposed = "agent:proposed";

    /// <summary><see cref="Start"/> is left out. CADE puts it only on an issue it creates from an approved split.</summary>
    public static IReadOnlyList<string> Writable { get; } = [NeedsSpec, Routine, NeedsDecision, AwaitingOwner, Proposed];
}
