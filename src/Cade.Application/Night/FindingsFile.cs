namespace Cade.Application.Night;

public sealed record FindingsFile(IReadOnlyList<FindingLine> Lines, IReadOnlyList<string> Problems, bool Cut);
