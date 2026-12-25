namespace Cade.Application.Night.Sweep;

/// <summary>Trimmed and within the limits of the findings file, and not redacted yet.</summary>
public sealed record FindingLine(string Text, string? Path, string? Evidence, string? Category);
