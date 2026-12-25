using Cade.Domain.Errors;

namespace Cade.Application.Sandbox.Mounts;

public sealed record HarnessLocation
{
    private const string Rule = "it must be an absolute path";

    private HarnessLocation(string value) => Value = value;

    public string Value { get; }

    public static HarnessLocation Parse(string value) =>
        Follows(value)
            ? new HarnessLocation(value)
            : throw new InvalidInputException($"Harness location '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => Path.IsPathFullyQualified(value);
}
