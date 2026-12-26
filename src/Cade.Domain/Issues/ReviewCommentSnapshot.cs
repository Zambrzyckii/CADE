namespace Cade.Domain.Issues;

public sealed record ReviewCommentSnapshot(long Id, HostUser Author, string Body, string Path, DateTimeOffset CreatedAt);
