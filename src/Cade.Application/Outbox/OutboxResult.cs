using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public abstract record OutboxResult
{
    public sealed record PullRequestOpened(PullRequestRef PullRequest) : OutboxResult;

    public sealed record CommentPosted(long CommentId) : OutboxResult;

    public sealed record IssueCreated(IssueNumber Number) : OutboxResult;

    public sealed record Done : OutboxResult;
}
