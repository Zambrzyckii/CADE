using Cade.Domain.Repositories;

namespace Cade.Application.Night;

public sealed record InterruptedJob(RepositoryId Repository, DateOnly Night);
