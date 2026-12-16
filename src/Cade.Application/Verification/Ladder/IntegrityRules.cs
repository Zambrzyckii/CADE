using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Ladder;

public sealed record IntegrityRules(
    IReadOnlyList<string> TestCaseMarkers,
    IReadOnlyList<string> SkipMarkers,
    IReadOnlyList<string> AssertionMarkers,
    IReadOnlyList<PathGlob> ConfigFiles);
