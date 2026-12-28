using Cade.Domain.Repositories.Items;

namespace Cade.Application.Outbox.Labels;

public sealed record StartIssuePayload(RepositoryItemId Item);
