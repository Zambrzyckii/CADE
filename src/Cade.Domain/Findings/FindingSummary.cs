namespace Cade.Domain.Findings;

/// <summary>Evidence and Category are null for a finding of the reviewer.</summary>
public sealed record FindingSummary(
    FindingKey Key,
    FindingSource Source,
    string Text,
    string? Path,
    string? Evidence,
    string? Category,
    DateTimeOffset CreatedAt);
