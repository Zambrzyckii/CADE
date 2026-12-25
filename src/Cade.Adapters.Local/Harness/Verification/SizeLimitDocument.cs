namespace Cade.Adapters.Local.Harness.Verification;

internal sealed class SizeLimitDocument
{
    public int ProductionFiles { get; init; }

    public int ProductionLines { get; init; }

    public int TestFiles { get; init; }

    public int TestLines { get; init; }

    public List<string> Ignored { get; init; } = [];
}
