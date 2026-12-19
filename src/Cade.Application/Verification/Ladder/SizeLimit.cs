using Cade.Application.Verification.Changes;

namespace Cade.Application.Verification.Ladder;

public sealed record SizeLimit(
    int ProductionFiles, int ProductionLines, int TestFiles, int TestLines, IReadOnlyList<PathGlob> Ignored);
