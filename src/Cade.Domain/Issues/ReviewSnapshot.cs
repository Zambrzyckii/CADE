namespace Cade.Domain.Issues;

public sealed record ReviewSnapshot(long Id, HostUser Author, string Body, ReviewState State, DateTimeOffset SubmittedAt);
