namespace Cade.Domain.Repositories;

public sealed record PullRequestSnapshot(PullRequestState State, CommitId HeadCommit, DateTimeOffset? ChangedAt)
{
    public IReadOnlyList<string> Labels { get; init; } = [];
}
