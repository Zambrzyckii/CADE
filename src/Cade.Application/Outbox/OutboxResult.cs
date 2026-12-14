using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record OutboxResult(PullRequestRef? PullRequest)
{
    public static OutboxResult None { get; } = new((PullRequestRef?)null);

    public long? CommentId { get; init; }
}
