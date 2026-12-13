namespace Cade.Domain.Repositories;

public sealed record PullRequestState(PullRequestStatus Status, CommitId Head, DateTimeOffset? ChangedAt);
