namespace Cade.Adapters.Local.Harness.Verification;

internal sealed class IntegrityDocument
{
    public required List<string> TestCaseMarkers { get; init; }

    public required List<string> SkipMarkers { get; init; }

    public required List<string> AssertionMarkers { get; init; }

    public required List<string> ConfigFiles { get; init; }
}
