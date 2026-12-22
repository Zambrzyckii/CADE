using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record CloseIssuePayload(RepositoryId Repository, IssueNumber Number, string Comment);
