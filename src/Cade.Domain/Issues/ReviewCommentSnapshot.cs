namespace Cade.Domain.Issues;

/// <summary>Body is "" when the host has none.</summary>
public sealed record ReviewCommentSnapshot(long Id, HostUser Author, string Body, string Path, DateTimeOffset CreatedAt);
