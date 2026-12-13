namespace Cade.Application.Verification;

public sealed record SizeLimit(int ProductionFiles, int ProductionLines, int TestFiles, int TestLines, IReadOnlyList<PathGlob> Ignored);
