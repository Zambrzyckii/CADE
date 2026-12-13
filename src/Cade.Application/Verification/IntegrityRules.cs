namespace Cade.Application.Verification;

public sealed record IntegrityRules(
    IReadOnlyList<string> TestCaseMarkers,
    IReadOnlyList<string> SkipMarkers,
    IReadOnlyList<string> AssertionMarkers,
    IReadOnlyList<PathGlob> ConfigFiles);
