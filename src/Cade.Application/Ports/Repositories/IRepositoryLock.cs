using Cade.Domain.Repositories;

namespace Cade.Application.Ports.Repositories;

public interface IRepositoryLock
{
    Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct);
}
