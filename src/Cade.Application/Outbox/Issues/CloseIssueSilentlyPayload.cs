using Cade.Domain.Repositories.Items;

namespace Cade.Application.Outbox.Issues;

public sealed record CloseIssueSilentlyPayload(RepositoryItemId Item);
