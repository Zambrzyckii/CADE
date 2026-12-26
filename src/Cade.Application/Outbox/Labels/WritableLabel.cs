using Cade.Application.Intake.Labels;
using Cade.Domain.Errors;

namespace Cade.Application.Outbox.Labels;

public sealed record WritableLabel
{
    private const string Rule = "it is not one CADE writes";

    public static readonly WritableLabel NeedsSpec = Parse(AgentLabels.NeedsSpec);
    public static readonly WritableLabel Routine = Parse(AgentLabels.Routine);
    public static readonly WritableLabel NeedsDecision = Parse(AgentLabels.NeedsDecision);
    public static readonly WritableLabel AwaitingOwner = Parse(AgentLabels.AwaitingOwner);
    public static readonly WritableLabel Proposed = Parse(AgentLabels.Proposed);

    private WritableLabel(string value) => Value = value;

    public string Value { get; }

    public static WritableLabel Parse(string value) =>
        Follows(value)
            ? new WritableLabel(value)
            : throw new InvalidInputException($"Label '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => AgentLabels.Writable.Contains(value);
}
