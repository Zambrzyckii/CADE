namespace Cade.Adapters.Local.Harness.Policy;

internal sealed class NeverAloneDocument
{
    public required string Category { get; init; }

    public List<string> Paths { get; init; } = [];
}
