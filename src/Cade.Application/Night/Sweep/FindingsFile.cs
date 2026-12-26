namespace Cade.Application.Night.Sweep;

public sealed record FindingsFile(IReadOnlyList<FindingLine> Lines, IReadOnlyList<string> Problems, bool Cut);
