namespace Cade.Domain.Issues;

/// <summary>Body is "" when the host has none.</summary>
public sealed record ReviewSnapshot(long Id, HostUser Author, string Body, ReviewState State, DateTimeOffset SubmittedAt);
