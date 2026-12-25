namespace Cade.Application.Night;

/// <summary>
/// Problems names each line that gave no finding by its number and never quotes it.
/// Cut says that the file was over the byte limit, so what stood past the limit is in neither list.
/// </summary>
public sealed record FindingsFile(IReadOnlyList<FindingLine> Lines, IReadOnlyList<string> Problems, bool Cut);
