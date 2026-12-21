namespace Cade.Application.Intake;

public static class AgentLabels
{
    public const string Start = "agent";
    public const string NeedsSpec = "agent:needs-spec";
    public const string Routine = "agent:routine";
    public const string NeedsDecision = "agent:needs-decision";
    public const string AwaitingOwner = "agent:awaiting-owner";
    public const string Proposed = "agent:proposed";

    // The five labels CADE may add or remove. Start is never one of them. CADE puts Start only on an issue it creates from
    // a split the owner approved, through the create_issue handler.
    public static IReadOnlyList<string> Writable { get; } = [NeedsSpec, Routine, NeedsDecision, AwaitingOwner, Proposed];
}
