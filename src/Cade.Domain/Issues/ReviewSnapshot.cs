namespace Cade.Domain.Issues;

// Body is "" when the host has none.
public sealed record ReviewSnapshot(long Id, HostUser Author, string Body, ReviewState State, DateTimeOffset SubmittedAt);
