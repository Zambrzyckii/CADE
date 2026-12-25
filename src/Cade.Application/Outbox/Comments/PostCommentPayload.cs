using Cade.Application.Outbox.Issues;
using Cade.Domain.Repositories;

namespace Cade.Application.Outbox.Comments;

public sealed record PostCommentPayload(RepositoryId Repository, IssueTarget Target, string Body);
