namespace Cade.Adapters.Local.Harness.Policy;

internal sealed class RoutineDocument
{
    public required string Name { get; init; }

    public List<string> OnlyPaths { get; init; } = [];

    public List<string> Kinds { get; init; } = [];

    public List<string> Labels { get; init; } = [];

    public int? MaxLines { get; init; }
}
