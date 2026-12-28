using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Application.RepositoryCopy;

public sealed record ChecksDue(RepositoryItemId Item, CommitId Head);
