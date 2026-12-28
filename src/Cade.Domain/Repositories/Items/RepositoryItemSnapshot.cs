using Cade.Domain.Issues;

namespace Cade.Domain.Repositories.Items;

public sealed record RepositoryItemSnapshot(
    IssueNumber Number, RepositoryItemKind Kind, RepositoryItemState State, string Title, string Body, HostUser Author,
    IReadOnlyList<string> Labels, DateTimeOffset CreatedAt, DateTimeOffset ChangedAt, DateTimeOffset? ClosedAt,
    PullRequestDetail? PullRequest);
