using Cade.Domain.Errors;

namespace Cade.Domain.Workspaces;

public sealed record WorkspaceLocation
{
    private WorkspaceLocation(string value) => Value = value;

    public string Value { get; }

    public static WorkspaceLocation Parse(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new InvalidInputException($"Workspace location '{value}' must not be empty.")
            : new WorkspaceLocation(value);

    public override string ToString() => Value;
}
