namespace Cade.Adapters.Local.Harness.Verification;

internal sealed class SpecificationDocument
{
    public required List<string> Scenarios { get; init; }

    public required List<string> Driver { get; init; }

    public required string PendingFile { get; init; }
}
