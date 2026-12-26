namespace Cade.Adapters.Local.Harness.Verification;

internal sealed class CheckDocument
{
    public string Name { get; init; } = "";

    public string Run { get; init; } = "";

    public int TimeoutSeconds { get; init; }
}
