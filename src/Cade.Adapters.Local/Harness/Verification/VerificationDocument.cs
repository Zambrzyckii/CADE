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

internal sealed class CheckDocument
{
    public string Name { get; init; } = "";

    public string Run { get; init; } = "";

    public int TimeoutSeconds { get; init; }
}

internal sealed class SizeLimitDocument
{
    public int ProductionFiles { get; init; }

    public int ProductionLines { get; init; }

    public int TestFiles { get; init; }

    public int TestLines { get; init; }

    public List<string> Ignored { get; init; } = [];
}

internal sealed class IntegrityDocument
{
    public required List<string> TestCaseMarkers { get; init; }

    public required List<string> SkipMarkers { get; init; }

    public required List<string> AssertionMarkers { get; init; }

    public required List<string> ConfigFiles { get; init; }
}

internal sealed class SpecificationDocument
{
    public required List<string> Scenarios { get; init; }

    public required List<string> Driver { get; init; }

    public required string PendingFile { get; init; }
}

internal sealed class ReviewDocument
{
    public List<string> ShownInFull { get; init; } = [];

    public List<string> NotShown { get; init; } = [];

    public List<string> PackageLocks { get; init; } = [];
}
