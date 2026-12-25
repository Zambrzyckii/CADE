using Cade.Application.Outbox.Issues;
using Cade.Domain.Repositories;

namespace Cade.Application.Outbox.Labels;

public sealed record AddLabelsPayload(RepositoryId Repository, IssueTarget Target, IReadOnlyList<WritableLabel> Labels);
