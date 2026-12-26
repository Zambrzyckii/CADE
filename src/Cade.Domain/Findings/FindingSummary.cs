namespace Cade.Domain.Findings;

// Evidence and Category are null for a finding of the reviewer.
public sealed record FindingSummary(
    FindingKey Key,
    FindingSource Source,
    string Text,
    string? Path,
    string? Evidence,
    string? Category,
    DateTimeOffset CreatedAt);
