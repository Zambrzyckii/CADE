using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record PostCommentPayload(RepositoryId Repository, IssueTarget Target, string Body);
