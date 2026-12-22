namespace Cade.Domain.Issues;

// A comment on a line of a changed file. Body is "" when the host has none.
public sealed record ReviewCommentSnapshot(long Id, HostUser Author, string Body, string Path, DateTimeOffset CreatedAt);
