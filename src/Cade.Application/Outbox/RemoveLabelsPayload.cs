using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record RemoveLabelsPayload(RepositoryId Repository, IssueTarget Target, IReadOnlyList<WritableLabel> Labels);
