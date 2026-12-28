using Cade.Domain.Issues;
using Cade.Domain.Repositories;

namespace Cade.Application.RepositoryCopy;

public sealed record WatchedRepository(RepositoryId Repository, string BaseBranch, HostUser Owner);
