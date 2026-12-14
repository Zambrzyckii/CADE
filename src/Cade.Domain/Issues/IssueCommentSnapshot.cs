namespace Cade.Domain.Issues;

public sealed record IssueCommentSnapshot(long Id, HostUser Author, string Body, DateTimeOffset CreatedAt);
