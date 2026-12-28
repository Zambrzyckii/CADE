using Cade.Domain.Repositories.Items;

namespace Cade.Application.Outbox.Labels;

public sealed record ChangeLabelsPayload(RepositoryItemId Item, IReadOnlyList<OwnerLabel> Add, IReadOnlyList<OwnerLabel> Remove);
