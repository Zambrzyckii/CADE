using Cade.Domain.Errors;

namespace Cade.Application.Sandbox.Mounts;

public sealed record HandoffLocation
{
    private const string Rule = "it must be an absolute path";

    private HandoffLocation(string value) => Value = value;

    public string Value { get; }

    public static HandoffLocation Parse(string value) =>
        Follows(value)
            ? new HandoffLocation(value)
            : throw new InvalidInputException($"Handoff location '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => Path.IsPathFullyQualified(value);
}
