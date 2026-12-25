namespace Cade.Adapters.Local.Harness.Verification;

internal sealed class VerificationDocument
{
    public required List<CheckDocument> Verifiers { get; init; }

    public List<CheckDocument> Architecture { get; init; } = [];

    public required List<string> TestFiles { get; init; }

    public required SizeLimitDocument SizeLimit { get; init; }

    public required IntegrityDocument Integrity { get; init; }

    public SpecificationDocument? Specification { get; init; }

    public ReviewDocument Review { get; init; } = new();
}
