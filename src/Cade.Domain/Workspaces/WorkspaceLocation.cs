using Cade.Domain.Errors;

namespace Cade.Domain.Workspaces;

public sealed record WorkspaceLocation
{
    private const string Rule = "it must not be empty or whitespace";

    private WorkspaceLocation(string value) => Value = value;

    public string Value { get; }

    public static WorkspaceLocation Parse(string value) =>
        Follows(value)
            ? new WorkspaceLocation(value)
            : throw new InvalidInputException($"Workspace location '{value}' is invalid, {Rule}.");

    public override string ToString() => Value;

    private static bool Follows(string value) => !string.IsNullOrWhiteSpace(value);
}
