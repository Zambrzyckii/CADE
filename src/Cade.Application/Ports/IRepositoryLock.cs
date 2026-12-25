using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IRepositoryLock
{
    Task<IAsyncDisposable> AcquireAsync(RepositoryId repository, CancellationToken ct);
}
