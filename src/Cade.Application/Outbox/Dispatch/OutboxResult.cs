using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Outbox.Dispatch;

public abstract record OutboxResult
{
    public sealed record PullRequestOpened(PullRequestRef PullRequest) : OutboxResult;

    public sealed record CommentPosted(long CommentId) : OutboxResult;

    public sealed record IssueCreated(IssueNumber Number) : OutboxResult;

    public sealed record Done : OutboxResult;
}
