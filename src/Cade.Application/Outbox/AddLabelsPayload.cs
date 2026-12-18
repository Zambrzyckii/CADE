using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record AddLabelsPayload(RepositoryId Repository, IssueTarget Target, IReadOnlyList<WritableLabel> Labels);
