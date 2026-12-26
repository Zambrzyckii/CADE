using Cade.Domain.Repositories;

namespace Cade.Application.Outbox.Issues;

public sealed record CloseIssuePayload(RepositoryId Repository, IssueNumber Number, string Comment);
