using Cade.Application.Outbox.Comments;
using Cade.Domain.Repositories;

namespace Cade.Adapters.Postgres.Outbox.Payloads;

internal sealed record CommentDto(string Repository, TargetDto Target, string Body)
{
    public static CommentDto From(PostCommentPayload payload) =>
        new(payload.Repository.ToString(), TargetDto.From(payload.Target), payload.Body);

    public PostCommentPayload ToPayload(string key) => new(RepositoryId.Parse(Repository), Target.ToIssueTarget(key), Body);
}
