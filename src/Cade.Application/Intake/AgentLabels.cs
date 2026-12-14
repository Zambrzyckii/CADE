namespace Cade.Application.Intake;

public static class AgentLabels
{
    public const string Start = "agent";
    public const string NeedsSpec = "agent:needs-spec";
    public const string Routine = "agent:routine";
    public const string NeedsDecision = "agent:needs-decision";
    public const string AwaitingOwner = "agent:awaiting-owner";

    // The four labels the factory may add or remove. Start is never one of them, so only the owner starts work.
    public static IReadOnlyList<string> Writable { get; } = [NeedsSpec, Routine, NeedsDecision, AwaitingOwner];
}
