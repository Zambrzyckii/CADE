namespace Cade.Application.Night;

// One finding as a sweep wrote it, trimmed and within the limits of the file, and not redacted yet.
public sealed record FindingLine(string Text, string? Path, string? Evidence, string? Category);
